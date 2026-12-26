using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using AxlCompiler.Binding;

// ReSharper disable CompareOfFloatsByEqualityOperator

namespace AxlCompiler.Mir.Interpreter;

public sealed class Miri
{
    private sealed class OutOfFuelException : Exception;

    private sealed class CannotEvaluateConstException : Exception;

    private readonly MirProgram _program;
    private readonly MiriContext _context;
    private readonly Stack<Frame> _frames = [];

    private readonly Dictionary<ConstArrayValue, ArrayValue> _arrayConsts = [];
    private readonly List<Stream> _files = [];
    private readonly StructValue _unitValue;
    private int? _fuel;

    private Frame Frame => _frames.Peek();
    
    private Miri(MirProgram program, MiriContext context)
    {
        _program = program;
        _context = context;
        _unitValue = new StructValue();
        _fuel = context.Fuel;
    }

    public static MiriResult Run(MirProgram program, MiriContext context)
        => Run(program.Entry, program, context);

    public static MiriResult Run(MutMirFunction function, MirProgram program, MiriContext context)
    {
        Guard.MustBe(function.Parameters.Length == 0);

        var miri = new Miri(program, context);
        miri._files.Add(context.StdIn);
        miri._files.Add(context.StdOut);
        miri._files.Add(context.StdErr);

        try
        {
            var miriReturnValue = miri.Call(function, []);
            var constReturnValue = ToConstValue(miriReturnValue);
            if (constReturnValue is null)
                return new MiriResult.HeapAllocatedConst();

            return new MiriResult.Ok(constReturnValue.Value);
        }
        catch (PanicException panic)
        {
            var utf8 = Encoding.UTF8.GetBytes(panic.Message + "\n" + miri.StackTrace());
            context.StdErr.Write("Miri panicked: "u8);
            context.StdErr.Write(utf8, 0, utf8.Length);
            context.StdErr.Write("\n"u8);
            return new MiriResult.Panicked();
        }
        catch (OutOfFuelException)
        {
            return new MiriResult.OutOfFuel();
        }
        catch (CannotEvaluateConstException)
        {
            return new MiriResult.CannotEvaluateConst();
        }
        catch (Exception e)
        {
            var message = e.Message + "\n" + miri.StackTrace();
            throw new Exception(message, e);
        }
    }

    private string StackTrace()
    {
        var builder = new StringBuilder();
        foreach (var frame in _frames)
        {
            builder.Append("at ");
            builder.Append(frame.Function.DisplayName);
            builder.Append(": ");
            builder.Append(frame.Formatter.FormatBlockName(frame.CurrentBlock));
            builder.Append(", ");
            if (frame.CurrentInstruction is { } instruction)
                builder.Append(instruction);
            else
                builder.Append("terminator");

            builder.AppendLine();
        }

        return builder.ToString();
    }


    #region Values

    private object ToMiriValue(ConstValue constValue) => constValue switch
    {
        ConstStructValue constStructValue => ToMiriValue(constStructValue),
        ConstArrayValue constArray => ToMiriValue(constArray),
        ConstVariantValue constVariant => new EnumVariantValue(constVariant.Variant, ToMiriValue(constVariant.Payload)),
        bool or double or float or byte or int or long  => constValue.Value,
    };


    private ArrayValue ToMiriValue(ConstArrayValue constArray)
    {
        if (!_arrayConsts.TryGetValue(constArray, out var array))
        {
            array = new ArrayValue([.. constArray.Values.Select(item => item is { } constItem ? ToMiriValue(constItem) : null)])
            {
                IsShared = true,
            };
            _arrayConsts[constArray] = array;
        }

        return array;
    }
 
    private StructValue ToMiriValue(ConstStructValue constStruct)
    {
        var value = new StructValue();
        foreach (var kvp in constStruct.FieldValues)
            value.FieldRef(kvp.Key) = ToMiriValue(kvp.Value);
        return value;
    }


    private static ConstValue? ToConstValue(object miriValue) => miriValue switch
    {
        StructValue structValue => ToConstValue(structValue),
        EnumVariantValue variantValue => ToConstValue(variantValue.PayloadRef()) is { } constPayload
            ? new ConstVariantValue(variantValue.Variant, constPayload)
            : (ConstValue?)null,
        bool b => b,
        byte b => b,
        double d => d,
        float f => f,
        int i => i,
        long l => l,
        ArrayValue arrayValue => ToConstValue(arrayValue),
        ClassValue or Pointer => null,
        _ => throw new UnreachableException($"Unknown miri value type {miriValue.GetType().Name}.")
    };

    private static ConstValue? ToConstValue(ArrayValue arrayValue)
    {
        var array = ImmutableArray.CreateBuilder<ConstValue?>(initialCapacity: arrayValue.Values.Length);
        foreach (var item in arrayValue.Values)
        {
            if (item is null)
            {
                array.Add(null);
                continue;
            }
            
            if (ToConstValue(item) is not { } constItem)
                return null;
            
            array.Add(constItem);
        }

        return new ConstArrayValue(array.DrainToImmutable());
    }

    private static ConstValue? ToConstValue(StructValue structValue)
    {
        
        var dict = structValue.FieldValues.ToDictionary(kvp => kvp.Key, kvp => ToConstValue(kvp.Value));
        if (dict.Values.Any(v => v is null)) return null;
        
        return new ConstStructValue(dict.ToFrozenDictionary(kvp => kvp.Key, kvp => kvp.Value!.Value));
    }

    private object Copy(object value)
    {
        if (value is StructValue structValue)
        {
            var copy = new StructValue();
            foreach (var fieldAndValue in structValue.FieldValues)
                copy.FieldRef(fieldAndValue.Key) = Copy(fieldAndValue.Value);
            return copy;
        }

        if (value is EnumVariantValue variantValue)
            return new EnumVariantValue(variantValue.Variant, Copy(variantValue.PayloadRef()));

        if (value is ArrayValue array)
        {
            // Just set the flag and return the same value
            // to mimic copy-on-write.
            array.IsShared = true;
            return array;
        }

        return value;
    }

    #endregion

    private void UseFuel()
    {
        _context.Benchmark?.UseFuel();
        
        _fuel--;
        if (_fuel is <= 0)
            throw new OutOfFuelException();
    }


    private Pointer PointerTo(Place place) =>
        place switch
        {
            Place.Local local => new Pointer(new PointerRoot.Local(Frame, local.Def)),
            Place.Field field => PointerToField(field),

            Place.Payload payload => PointerTo(payload.Subject).ExtendByPayload(payload.AsVariant),
            
            Place.Deref { Reference: var ptr } => (Pointer)Read(ptr),
            Place.Discard => throw new InvalidOperationException("Cannot make pointer to discard."),
            Place.Error => throw new UnreachableException(),
        };

    private Pointer PointerToField(Place.Field place)
    {
        var pointerToReceiver = PointerTo(place.Receiver);
        var receiverValue = Read(pointerToReceiver);
        return receiverValue switch
        {
            ClassValue classValue => new Pointer(new PointerRoot.ClassField(classValue, place.FieldSymbol)),
            StructValue => pointerToReceiver.ExtendByField(place.FieldSymbol),
            _ => throw new InvalidOperationException($"{receiverValue.GetType().Name} has no fields.")
        };
    }

    private static object Read(Pointer pointer)
    {
        // A pointer follows only struct fields after the root. It resets
        // at every class or buffer value.
        
        var current = pointer.Root.Read();
        foreach (var projection in pointer.Path)
            current = FollowProjection(current, projection);

        return current;
    }

    private static void StoreThrough(Pointer pointer, object value)
    {
        // A pointer follows only struct fields after the root. It resets
        // at every class or buffer value.

        if (pointer.Path.Length == 0)
        {
            pointer.Root.Store(value);
            return;
        }

        var current = pointer.Root.Read();

        for (var i = 0; i < pointer.Path.Length; i++)
        {
            if (i == pointer.Path.Length - 1)
            {
                FollowProjection(current, pointer.Path[i]) = value;
                return;
            }

            current = FollowProjection(current, pointer.Path[i]);
        }

        throw new UnreachableException();
    }

    private static ref object FollowProjection(object value, Projection projection)
    {
        if (projection is Projection.Field fieldProj)
            return ref FollowFieldProjection(value, fieldProj);
        if (projection is Projection.Payload payloadProj)
            return ref FollowPayloadProjection(value, payloadProj);

        throw new UnreachableException($"Unknown projection type {projection.GetType().Name}");
    }
    
    private static ref object FollowFieldProjection(object value, Projection.Field projection)
    {
        if (value is not StructValue structValue)
            throw new InvalidOperationException("Field projection on something else than a struct.");

        return ref structValue.FieldRef(projection.FieldSymbol);
    }

    private static ref object FollowPayloadProjection(object value, Projection.Payload projection)
    {
        if (value is not EnumVariantValue variantValue)
            throw new InvalidOperationException("Payload projection on something else than a variant.");
        if (variantValue.Variant != projection.AsVariant)
            throw new InvalidOperationException("Payload projection casts to inactive variant.");

        return ref variantValue.PayloadRef();
    }
    
    private void Store(Place place, object value)
    {
        // Going through a pointer tests pointer logic and keeps a single path for read and store.
        // Fast-path for locals increases the performance tremendously.
        
        if (place is Place.Local local)
        {
            Frame.Store(local.Def, value);
            return;
        }
        
        if (place is Place.Discard)
            return;
        
        StoreThrough(PointerTo(place), value);
    }

    private object Read(Place place)
    {
        // Going through a pointer tests pointer logic and keeps a single path for read and store.
        // Fast-path for locals increases the performance tremendously.
        
        if (place is Place.Local local)
            return Frame.Read(local.Def);
        
        if (place is Place.Discard)
            throw new InvalidOperationException("Cannot read from discard.");
        return Read(PointerTo(place));
    }


    private Frame PrepareFrame(MutMirFunction mirFun, ImmutableArray<object> arguments)
    {
        var frame = new Frame(mirFun);
        for (var i = 0; i < mirFun.Parameters.Length; i++)
            frame.Store(mirFun.Parameters[i], arguments[i]);
        
        return frame;
    }
    
    private object Call(MutMirFunction mirFun, ImmutableArray<object> arguments)
    {
        using var frame = PrepareFrame(mirFun, arguments);
        _frames.Push(frame);
        
        _context.Benchmark?.AddCall();
        
        while (true)
        {
            while(frame.CurrentInstruction is int i && i < frame.CurrentBlock.Instructions.Count)
            {
                _context.Benchmark?.AddInstruction();
                RunInstruction(frame.CurrentBlock.Instructions[i]);
                frame.CurrentInstruction++;
            }

            // Terminator counts as one instruction
            frame.CurrentInstruction = null;
            _context.Benchmark?.AddInstruction();

            if (frame.CurrentBlock.Terminator is Terminator.Return)
            {
                _frames.Pop();
                return frame.Read(mirFun.Return);
            }

            var prevBlock = frame.CurrentBlock;
            frame.CurrentBlock = EvaluateTerminator(frame.CurrentBlock.Terminator);
            frame.CurrentInstruction = 0;

            // This is a rough estimate of backward edges. It overcounts, because it depends
            // on instantiation order rather than a pass. But this still protects infinite
            // cycles, provide some "linear code" freedom and is a quick check without another
            // pass on Mir.
            if (mirFun.BasicBlocks.FindFirstIndex(frame.CurrentBlock) <= mirFun.BasicBlocks.FindFirstIndex(prevBlock))
                UseFuel();
        }
    }

    private MutBasicBlock EvaluateTerminator(Terminator? terminator) => terminator switch
    {
        Terminator.Goto @goto => @goto.Block,
        Terminator.Branch branch => (bool)EvaluateOperand(branch.Condition)
            ? branch.True
            : branch.False,
        Terminator.SwitchEnum switchEnum => EvaluateSwitchEnum(switchEnum),

        Terminator.Return => throw new UnreachableException("Handled above."),
        Terminator.Unreachable => throw new InvalidOperationException("Ran into unreachable code."),
        Terminator.MissingReturn => throw new InvalidOperationException("Cannot execute missing return."),
        null => throw new InvalidOperationException("Missing terminator."),
    };

    private MutBasicBlock EvaluateSwitchEnum(Terminator.SwitchEnum switchEnum)
    {
        var operand = (EnumVariantValue)EvaluateOperand(switchEnum.Operand);
        return switchEnum.JumpPairs.First(pair => pair.Item1 == operand.Variant).Item2;
    }
    
    private Void RunInstruction(Instruction instruction) => instruction switch
    {
        Instruction.Assign assign => RunAssign(assign),
        Instruction.Call call => RunCall(call),
        Instruction.Operator op => RunOperator(op),
        Instruction.OperatorWithOverflow op => RunOperatorWithOverflow(op),
        Instruction.NewClass newClass => RunNewClass(newClass),
        Instruction.NewStruct newStruct => RunNewStruct(newStruct),
        Instruction.VmCall vmCall => RunVmCall(vmCall),
        Instruction.PanicIf panic => RunPanicIf(panic),
        Instruction.Variant variant => RunVariant(variant),
    };

    private Void RunVmCall(Instruction.VmCall vmCall)
    {
        var value = EvaluateVmCall(vmCall.Kind,
        [
            .. vmCall.Arguments.Select(a => EvaluateOperand(a))
        ]);
        Store(vmCall.Target, value);
        return new Void();
    }

    private Void RunPanicIf(Instruction.PanicIf panic)
    {
        var condition = (bool)EvaluateOperand(panic.Condition);
        if (condition)
        {
            var message = (StructValue)EvaluateOperand(panic.Message);
            var axlBuffer = ((ArrayValue)message.FieldValues.Values.First()).Values.AsSpan();
            var utf8Bytes = CastToByteArray(axlBuffer);
            throw new PanicException(Encoding.UTF8.GetString(utf8Bytes));
        }

        return new Void();
    }
    
    private Void RunNewClass(Instruction.NewClass newClass)
    {
        _context.Benchmark?.AddAllocation();
        var value = new ClassValue(newClass.Class);
        Store(newClass.Target, value);
        return new Void();
    }

    private Void RunNewStruct(Instruction.NewStruct newStruct)
    {
        // A real backend will do nothing here. We can use the chance to put
        // the struct object here, so we don't have to do it on frame preparation.
        
        Store(newStruct.Target, new StructValue());
        return new Void();
    }

    private Void RunOperator(Instruction.Operator op)
    {
        var arg0 = EvaluateOperand(op.Arguments[0]);
        var arg1 = op.Arguments.Length > 1 ? EvaluateOperand(op.Arguments[1]) : null;
                
        var value = EvaluateOperator(op.Kind, arg0, arg1);
        Store(op.Target, value);
        return new Void();
    }

    private Void RunOperatorWithOverflow(Instruction.OperatorWithOverflow op)
    {
        var left = EvaluateOperand(op.Left);
        var right = EvaluateOperand(op.Right);

        var (result, ovf) = EvaluateOperatorWithOverflow(op.Kind, left, right);
        Store(op.ResultTarget, result);
        Store(op.OverflowTarget, ovf);
        return new Void();
    }
    
    private Void RunCall(Instruction.Call call)
    {
        UseFuel();
                
        var mirFun = _program.GetMirFunction(call.Fun);
        var value = Call(mirFun,
        [
            .. call.Arguments.Select(a => EvaluateOperand(a))
        ]);
        Store(call.Target, value);
        return new Void();
    }

    private Void RunAssign(Instruction.Assign assign)
    {
        var value = EvaluateOperand(assign.Value);
        Store(assign.Target, value);
        return new Void();
    }

    private Void RunVariant(Instruction.Variant variant)
    {
        var value = new EnumVariantValue(variant.VariantSymbol,
            payload: EvaluateOperand(variant.Payload));
        Store(variant.Target, value);
        return new Void();
    }
    
    private object EvaluateOperand(Operand operand) => operand switch
    {
        Operand.Const @const => ToMiriValue(@const.Value),
        Operand.ConstEval constEval => EvaluateConstEval(constEval),
        Operand.Copy copy => Copy(Read(copy.Place)),
        Operand.Move move => Read(move.Place),
        Operand.Borrow borrow => Read(borrow.Place),
        Operand.Ref @ref => PointerTo(@ref.Place),
        Operand.Unreachable or Operand.Error => throw new UnreachableException()
    };
    
    private static object EvaluateOperator(OperatorKind opKind, object arg0, object? arg1) => opKind switch
    {
        // Switch expressions have a tendency to find the natural common type first
        // and then cast to object. E.g. a switch with arms int and long would implicitly
        // cast the int to long and then to object. Everything comes out as a boxed long.
        // This is a sharp C# (hah!) edge. Keep the (object) cast here, so the switch
        // always boxes the types directly.
        
        // ReSharper disable once RedundantCast
        OperatorKind.U8ToI32 => (object)(int)(byte)arg0,
        
        OperatorKind.AddI32Wrap => unchecked((int)arg0 + (int)arg1!),
        OperatorKind.SubI32Wrap => unchecked((int)arg0 - (int)arg1!),
        OperatorKind.DivFloorI32Uck => DivFloor((int)arg0, (int)arg1!),
        OperatorKind.ModFloorI32Uck => ModFloor((int)arg0, (int)arg1!),
        OperatorKind.MulI32Wrap => unchecked((int)arg0 * (int)arg1!),
        OperatorKind.EqualsI32 => (int)arg0 == (int)arg1!,
        OperatorKind.LessThanI32 => (int)arg0 < (int)arg1!,
        OperatorKind.WrapI32ToU8 => (byte)((int)arg0 & 0xFF),
        OperatorKind.I32ToF64 => (double)(int)arg0,
        OperatorKind.I32ToI64 => (long)(int)arg0,

        OperatorKind.AddI64Wrap => unchecked((long)arg0 + (long)arg1!),
        OperatorKind.SubI64Wrap => unchecked((long)arg0 - (long)arg1!),
        OperatorKind.DivFloorI64Uck => DivFloor((long)arg0, (long)arg1!),
        OperatorKind.ModFloorI64Uck => ModFloor((long)arg0, (long)arg1!),
        OperatorKind.MulI64Wrap => unchecked((long)arg0 * (long)arg1!),
        OperatorKind.EqualsI64 => (long)arg0 == (long)arg1!,
        OperatorKind.LessThanI64 => (long)arg0 < (long)arg1!,
        OperatorKind.RoundI64ToF64 => (double)(long)arg0,
        OperatorKind.RoundI64ToF32 => (float)(long)arg0, 
        OperatorKind.WrapI64ToI32 => (int)((long)arg0 & 0xFFFFFFFF), 
        
        OperatorKind.NegF32 => -(float)arg0,
        OperatorKind.AddF32 => (float)arg0 + (float)arg1!,
        OperatorKind.SubF32 => (float)arg0 - (float)arg1!,
        OperatorKind.DivF32 => (float)arg0 / (float)arg1!,
        OperatorKind.MulF32 => (float)arg0 * (float)arg1!,
        OperatorKind.EqualsF32 => (float)arg0 == (float)arg1!,
        OperatorKind.LessThanF32 => (float)arg0 < (float)arg1!,

        OperatorKind.NegF64 => -(double)arg0,
        OperatorKind.AddF64 => (double)arg0 + (double)arg1!,
        OperatorKind.SubF64 => (double)arg0 - (double)arg1!,
        OperatorKind.DivF64 => (double)arg0 / (double)arg1!,
        OperatorKind.MulF64 => (double)arg0 * (double)arg1!,
        OperatorKind.EqualsF64 => (double)arg0 == (double)arg1!,
        OperatorKind.LessThanF64 => (double)arg0 < (double)arg1!,
        OperatorKind.FloorF64 => Math.Floor((double)arg0),
        OperatorKind.CeilF64 => Math.Ceiling((double)arg0),
        OperatorKind.TruncF64 => Math.Truncate((double)arg0),
        OperatorKind.RoundTiesEvenF64 => Math.Round((double)arg0),
        OperatorKind.TruncF64ToI64Uck => (long)(double)arg0,

        OperatorKind.NotBool => !(bool)arg0,
        OperatorKind.EqualsBool => (bool)arg0 == (bool)arg1!,
    };

    private static T DivFloor<T>(T a, T b) where T: IBinaryInteger<T>, ISignedNumber<T>
    {
        var q = a / b;
        var r = a - q * b; // same as a % b, but reuses q
        if (r != T.Zero && (r < T.Zero) != (b < T.Zero))
            q--;
        return q;
    }

    private static T ModFloor<T>(T a, T b) where T : IBinaryInteger<T>, ISignedNumber<T>
    {
        var r = a % b;
        if (r != T.Zero && (r < T.Zero) != (b < T.Zero))
            r += b;
        return r;
    }

    private static (object WrappedResult, bool IsOverflow) EvaluateOperatorWithOverflow(OperatorWithOverflowKind opKind, 
        object arg0, object arg1)
    {
        return opKind switch
        {
            OperatorWithOverflowKind.AddI32Ovf => (ValueTuple<object, bool>)CheckedAdd((int)arg0, (int)arg1),
            OperatorWithOverflowKind.AddI64Ovf => CheckedAdd((long)arg0, (long)arg1),
            
            OperatorWithOverflowKind.SubI32Ovf => CheckedSub((int)arg0, (int)arg1),
            OperatorWithOverflowKind.SubI64Ovf => CheckedSub((long)arg0, (long)arg1),
            
            OperatorWithOverflowKind.MulI32Ovf => CheckedMulInt((int)arg0, (int)arg1),
            OperatorWithOverflowKind.MulI64Ovf => CheckedMulLong((long)arg0, (long)arg1),
        };
        
        (T, bool) CheckedAdd<T>(T a, T b) where T : IBinaryInteger<T>, ISignedNumber<T>
        {
            var r = unchecked(a + b);
            return (r, T.IsNegative((a ^ r) & (b ^ r)));
        }
        (T, bool) CheckedSub<T>(T a, T b) where T : IBinaryInteger<T>, ISignedNumber<T>
        {
            var r = unchecked(a - b);
            return (r, T.IsNegative((a ^ b) & (a ^ r)));
        }
        (int, bool) CheckedMulInt(int a, int b)
        {
            var r = (long)a * b;
            var wrapped = (int)r;
            return (wrapped, r != wrapped);
        }
        (long, bool) CheckedMulLong(long a, long b)
        {
            var hi = Math.BigMul(a, b, out var lo);
            return (lo, hi != (lo >> 63));
        }
    }

    private ArrayValue EnsureUniqueArray(Pointer ptr)
    {
        var array = (ArrayValue)Read(ptr);
        
        if (array.IsShared)
        {
            _context.Benchmark?.AddArrayCopy();
            var copy = array.Copy(Copy);
            StoreThrough(ptr, copy);
            return copy;
        }

        return array;
    }
    
    private object EvaluateVmCall(VmCallKind vmCallKind, ImmutableArray<object> args)
    {
        switch (vmCallKind)
        {
            case VmCallKind.NewUnfilledArray:
                _context.Benchmark?.AddAllocation();
                return new ArrayValue(new object?[(int)args[0]]);

            case VmCallKind.ArrayGetUck:
            {
                var array = (ArrayValue)args[0];
                var index = (int)args[1];
                var borrowedValue = array.Values[index] ?? throw new InvalidOperationException("Array value accessed before written.");
                return Copy(borrowedValue);
            }

            case VmCallKind.ArraySetUck:
            {
                // Note: Per magic fun definition, we own the value instead of getting a borrow.
                //       So we don't have to copy it here (this allows the caller to move if they like).

                var ptr = (Pointer)args[0];
                var array = EnsureUniqueArray(ptr);
                var index = (int)args[1];
                var value = args[2];

                array.Values[index] = value;
                return _unitValue;
            }

            case VmCallKind.ArrayCopyUck:
            {
                // fun @_ArrayCopyUck[T](source: Array[T], sourceStart: I32, mut target: Array[T], targetStart: I32, length: I32);

                var source = ((ArrayValue)args[0]).Values;
                var sourceStart = (int)args[1];

                var target = EnsureUniqueArray((Pointer)args[2]).Values;
                var targetStart = (int)args[3];
                var length = (int)args[4];
                
                Array.Copy(source, sourceStart, target, targetStart, length);
                for (var i = targetStart; i < targetStart + length; i++)
                {
                    if (target[i] is not { } item) continue;
                    target[i] = Copy(item);
                }

                return _unitValue;
            }

            case VmCallKind.ArrayLength:
                return ((ArrayValue)args[0]).Values.Length;
            
            case VmCallKind.WriteFile:
            {
                // fun WriteFile(handle: I32, buffer: Array[U8], start: I32, length: I32): I32;
                var handle = (int)args[0];
                var axlBuffer = ((ArrayValue)args[1]).Values.AsSpan();
                var start = (int)args[2];
                var length = (int)args[3];

                var byteBuffer = CastToByteArray(axlBuffer[start..(start + length)]);
                
                try
                {
                    _files[handle].Write(byteBuffer, 0, length);
                    return length;
                }
                catch (IOException)
                {
                    return -1;
                }
                catch (NotSupportedException)
                {
                    return -1;
                }
            }
            case VmCallKind.ReadFile:
            {
                // fun ReadFile(handle: I32, mut buffer: Array[U8], offset: I32, count: I32): I32;
                var handle = (int)args[0];
                var offset = (int)args[2];
                var length = (int)args[3];

                var target = EnsureUniqueArray((Pointer)args[1]).Values;
                
                try
                {
                    
                    var file = _files[handle];
                    var byteBuffer = new byte[length];
                    var read = file.Read(byteBuffer, 0, length);

                    for (var i = 0; i < read; i++)
                        target[i + offset] = byteBuffer[i];
                    return read;
                }
                catch (IOException)
                {
                    return -1;
                }
                catch (NotSupportedException)
                {
                    return -1;
                }
            }
            
            case VmCallKind.I32ToUtf8:
            case VmCallKind.I64ToUtf8:
            {
                var buffer = Encoding.UTF8.GetBytes(args[0].ToString()!);
                return new ArrayValue([.. buffer.Cast<object>()]);
            }

            case VmCallKind.F32ToUtf8:
            {
                var utf16Str = ((float)args[0]).ToString(CultureInfo.InvariantCulture);
                var buffer = Encoding.UTF8.GetBytes(utf16Str);
                return new ArrayValue([.. buffer.Cast<object>()]);
            }
            case VmCallKind.F64ToUtf8:
            {
                var utf16Str = ((double)args[0]).ToString(CultureInfo.InvariantCulture);
                var buffer = Encoding.UTF8.GetBytes(utf16Str);
                return new ArrayValue([.. buffer.Cast<object>()]);
            }

            default:
                throw new UnreachableException();
        }
    }

    private static byte[] CastToByteArray(ReadOnlySpan<object?> span)
    {
        var array = new byte[span.Length];
        for (var i = 0; i < array.Length; i++)
            array[i] = (byte)span[i]!;
        return array;
    }
    
    private object EvaluateConstEval(Operand.ConstEval constEval)
    {
        if (_context.TryGetConstEvaluation is null)
            return Call(_program.GetMirFunction(constEval.ConstSymbol), []);
        
        if (_context.TryGetConstEvaluation(constEval.ConstSymbol) is { } eval)
            return ToMiriValue(eval);

        throw new CannotEvaluateConstException();
    }
}