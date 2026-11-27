using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using AxlCompiler.Binding;
using AxlCompiler.Symbols;

// ReSharper disable CompareOfFloatsByEqualityOperator

namespace AxlCompiler.Mir.Interpreter;

public sealed class Miri
{
    private sealed class OutOfFuelException : Exception;

    private sealed class CannotEvaluateConstException : Exception;

    private readonly MirProgram _program;
    private readonly MiriContext _context;

    private readonly Dictionary<ConstUnsafeMutBufferU8Value, BufferValue> _literals = [];
    private readonly List<Stream> _files = [];
    private readonly StructValue _unitValue;
    private int? _fuel;

    private Miri(MirProgram program, MiriContext context)
    {
        _program = program;
        _context = context;
        _unitValue = new StructValue(context.UnitType);
        _fuel = context.Fuel;
    }

    public static MiriResult Run(MirProgram program, MiriContext context)
        => Run(program.Entry, program, context);

    public static MiriResult Run(MutMirFunction function, MirProgram program, MiriContext context)
    {
        Guard.MustBe(function.ParameterPlaces.Length == 0);

        var miri = new Miri(program, context);
        miri._files.Add(context.StdIn);
        miri._files.Add(context.StdOut);
        miri._files.Add(context.StdErr);
        
        try
        {
            var miriReturnValue = miri.Call(function, []);
            var constReturnValue = miri.ToConstValue(miriReturnValue);
            if (constReturnValue is null)
                return new MiriResult.HeapAllocatedConst();
            
            return new MiriResult.Ok(constReturnValue.Value);
        }
        catch (PanicException panic)
        {
            var utf8 = Encoding.UTF8.GetBytes(panic.Message);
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
    }


    #region Values

    private object ToMiriValue(ConstValue constValue) => constValue switch
    {
        ConstStructValue constStructValue => ToMiriValue(constStructValue),
        ConstUnsafeMutBufferU8Value u8Buffer => ToMiriValue(u8Buffer),
        bool or double or float or byte or int or long  => constValue.Value,
    };

    private BufferValue ToMiriValue(ConstUnsafeMutBufferU8Value u8Buffer)
    {
        if (!_literals.TryGetValue(u8Buffer, out var buffer))
        {
            buffer = new BufferValue([.. u8Buffer.Array.Cast<object>()], isFrozen: true);
            _literals[u8Buffer] = buffer;
        }

        return buffer;
    }
 
    private StructValue ToMiriValue(ConstStructValue constStruct)
    {
        var value = new StructValue(constStruct.Struct);
        foreach (var kvp in constStruct.FieldValues)
            value.Fields.Add(kvp.Key, ToMiriValue(kvp.Value));
        return value;
    }


    private ConstValue? ToConstValue(object miriValue) => miriValue switch
    {
        StructValue structValue => ToConstValue(structValue),
        bool b => b,
        byte b => b,
        double d => d,
        float f => f,
        int i => i,
        long l => l,
        BufferValue bufferValue => ToConstValue(bufferValue),
        ClassValue or Pointer => null,
        _ => throw new UnreachableException($"Unknown miri value type {miriValue.GetType().Name}.")
    };

    private static ConstValue? ToConstValue(BufferValue bufferValue)
    {
        var array = new byte[bufferValue.ReadOnly.Length];
        for (var i = 0; i < array.Length; i++)
        {
            if (bufferValue.ReadOnly[i] is not byte b)
                return null;
            array[i] = b;
        }
        return new ConstUnsafeMutBufferU8Value(array);
    }

    private ConstValue? ToConstValue(StructValue structValue)
    {
        var dict = structValue.Fields.ToDictionary(kvp => kvp.Key, kvp => ToConstValue(kvp.Value));
        if (dict.Values.Any(v => v is null)) return null;
        
        return new ConstStructValue(structValue.Symbol, dict.ToFrozenDictionary(kvp => kvp.Key, kvp => kvp.Value!.Value));
    }

    private static object Copy(object value)
    {
        if (value is StructValue structValue)
        {
            var copy = new StructValue(structValue.Symbol);
            foreach (var kvp in structValue.Fields)
                copy.Fields.Add(kvp.Key, Copy(kvp.Value));
            return copy;
        }

        return value;
    }

    #endregion

    private void UseFuel()
    {
        _fuel--;
        if (_fuel is <= 0)
            throw new OutOfFuelException();
    }


    private Pointer PointerTo(Place place, Frame frame) =>
        place switch
        {
            Place.Local local => new Pointer(new PointerRoot.Local(frame, local)),
            Place.Field field => PointerToField(field, frame),

            Place.Deref { Reference: var ptr } => (Pointer)Read(ptr, frame),
            Place.Discard => throw new InvalidOperationException("Cannot make pointer to discard."),
            Place.Error => throw new UnreachableException(),
        };

    private Pointer PointerToField(Place.Field place, Frame frame)
    {
        var pointerToReceiver = PointerTo(place.Receiver, frame);
        var receiverValue = Read(pointerToReceiver);
        return receiverValue switch
        {
            ClassValue classValue => new Pointer(new PointerRoot.ClassField(classValue, place.FieldSymbol)),
            StructValue => pointerToReceiver.Extend(place.FieldSymbol),
            _ => throw new InvalidOperationException($"{receiverValue.GetType().Name} has no fields.")
        };
    }

    private static object Read(Pointer pointer)
    {
        // A pointer follows only struct fields after the root. It resets
        // at every class or buffer value.
        
        var current = pointer.Root.Read();
        foreach (var field in pointer.Path)
        {
            if (current is not StructValue structValue)
                throw new InvalidOperationException("Miri pointer has non-struct value in its path.");

            current = structValue.Fields[field];
        }

        return current;
    }

    private static void StoreThrough(Pointer pointer, object value)
    {
        // A pointer follows only struct fields after the root. It resets
        // at every class or buffer value.

        if (pointer.Root.IsFrozen)
            throw new PanicException("Store in frozen memory.");

        if (pointer.Path.Length == 0)
        {
            pointer.Root.Store(value);
            return;
        }

        var current = pointer.Root.Read();

        for (var i = 0; i < pointer.Path.Length; i++)
        {
            if (current is not StructValue structValue)
                throw new InvalidOperationException("Miri pointer has non-struct value in its path.");

            if (i == pointer.Path.Length - 1)
            {
                structValue.Fields[pointer.Path[^1]] = value;
                return;
            }

            current = structValue.Fields[pointer.Path[i]];
        }

        throw new UnreachableException();
    }
    
    private void Store(Place place, Frame frame, object value)
    {
        // Going through a pointer tests pointer logic and keeps a single path for read and store.
        // Fast-path for locals increases the performance tremendously.
        
        if (place is Place.Local local)
        {
            frame.Store(local, value);
            return;
        }
        
        if (place is Place.Discard)
            return;
        
        StoreThrough(PointerTo(place, frame), value);
    }

    private object Read(Place place, Frame frame)
    {
        // Going through a pointer tests pointer logic and keeps a single path for read and store.
        // Fast-path for locals increases the performance tremendously.
        
        if (place is Place.Local local)
            return frame.Read(local);
        
        if (place is Place.Discard)
            throw new InvalidOperationException("Cannot read from discard.");
        return Read(PointerTo(place, frame));
    }


    private Frame PrepareFrame(MutMirFunction mirFun, ImmutableArray<object> arguments)
    {
        var frame = new Frame(mirFun.SlotCount);
        for (var i = 0; i < mirFun.ParameterPlaces.Length; i++)
            frame.Store(mirFun.ParameterPlaces[i], arguments[i]);
        
        // Initialize a struct value for each struct field, because these might
        // just be assigned into. This mimics a runtime, where structs are inlined.
        foreach (var structPlace in mirFun.Locals.Where(l => l is
                 {
                     Type: NamedTypeSymbol { Definition: StructDefinition },
                     Kind: not LocalKind.Parameter
                 }))
        {
            frame.Store(structPlace, new StructValue(structPlace.Type));
        }

        return frame;
    }
    
    private object Call(MutMirFunction mirFun, ImmutableArray<object> arguments)
    {
        using var frame = PrepareFrame(mirFun, arguments);
        
        var block = mirFun.Entry;
        while (true)
        {
            foreach (var instruction in block.Instructions)
                RunInstruction(instruction, frame);

            var prevBlockId = block.Id;
            switch (block.Terminator)
            {
                case Terminator.Goto @goto:
                    block = @goto.Block;
                    break;

                case Terminator.Branch branch:
                    var condition = EvaluateOperand(branch.Condition, frame);
                    block = (bool)condition ? branch.True : branch.False;
                    break;

                case Terminator.Return:
                    return Read(mirFun.ReturnPlace, frame);

                default:
                    throw new UnreachableException($"Unknown terminator {block.Terminator?.GetType().Name ?? "null"}");
            }
            
            // This is a rough estimate of backward edges. It overcounts, because it depends
            // on instantiation order rather than a pass. But this still protects infinite
            // cycles, provide some "linear code" freedom and is a quick check without another
            // pass on Mir.
            if (block.Id.Value <= prevBlockId.Value)
                UseFuel();
        }
    }

    private void RunInstruction(Instruction instruction, Frame frame)
    {
        switch (instruction)
        {
            case Instruction.Assign assign:
            {
                var value = EvaluateOperand(assign.Value, frame);
                Store(assign.Target, frame, value);
                break;
            }
            
            case Instruction.Call call:
            {
                UseFuel();
                
                var mirFun = _program.GetMirFunction(call.Fun);
                var value = Call(mirFun,
                [
                    .. call.Arguments.Select(a => EvaluateOperand(a, frame))
                ]);
                Store(call.Target, frame, value);
                break;
            }
            
            case Instruction.Operator intrinsic:
            {
                var arg0 = EvaluateOperand(intrinsic.Arguments[0], frame);
                var arg1 = intrinsic.Arguments.Length > 1 ? EvaluateOperand(intrinsic.Arguments[1], frame) : null;
                
                var value = EvaluateOperator(intrinsic.Kind, arg0, arg1);
                Store(intrinsic.Target, frame, value);
                break;
            }
            
            case Instruction.StructInit structInit:
            {
                var value = new StructValue(structInit.Struct);
                foreach (var kvp in structInit.FieldValues)
                    value.Fields.Add(kvp.Key, EvaluateOperand(kvp.Value, frame));
                Store(structInit.Target, frame, value);
                break;
            }
            
            case Instruction.ClassInit classInit:
            {
                var value = new ClassValue(classInit.Class);
                foreach (var kvp in classInit.FieldValues)
                    value.Fields.Add(kvp.Key, EvaluateOperand(kvp.Value, frame));

                Store(classInit.Target, frame, value);
                break;
            }
            
            case Instruction.Allocate allocate:
            {
                var value = new ClassValue(allocate.Class);
                Store(allocate.Target, frame, value);
                break;
            }
            
            case Instruction.VmCall vmCall:
            {
                var value = EvaluateVmCall(vmCall.Kind,
                [
                    .. vmCall.Arguments.Select(a => EvaluateOperand(a, frame))
                ]);
                Store(vmCall.Target, frame, value);
                break;
            }
            
            default:
                throw new ArgumentOutOfRangeException(nameof(instruction));
        }
    }

    private object EvaluateOperand(Operand operand, Frame frame) => operand switch
    {
        Operand.Const @const => ToMiriValue(@const.Value),
        Operand.ConstEval constEval => EvaluateConstEval(constEval),
        Operand.Copy copy => Copy(Read(copy.Place, frame)),
        Operand.Ref @ref => PointerTo(@ref.Place, frame),
        Operand.Unreachable or Operand.Error => throw new UnreachableException()
    };
    
    private static object EvaluateOperator(OperatorKind opKind, object arg0, object? arg1)=> opKind switch
    {
        OperatorKind.WidenU8ToI32 => (int)(byte)arg0,
        OperatorKind.TruncateI32ToU8 => (byte)((int)arg0 & 0xFF),
        
        OperatorKind.AddWrappedI32 => (int)arg0 + (int)arg1!,
        OperatorKind.SubWrappedI32 => (int)arg0 - (int)arg1!,
        OperatorKind.DivUncheckedI32 => (int)arg0 / (int)arg1!,
        OperatorKind.MulWrappedI32 => (int)arg0 * (int)arg1!,
        OperatorKind.EqualsI32 => (int)arg0 == (int)arg1!,
        OperatorKind.LessThanI32 => (int)arg0 < (int)arg1!,

        OperatorKind.AddWrappedI64 => (long)arg0 + (long)arg1!,
        OperatorKind.SubWrappedI64 => (long)arg0 - (long)arg1!,
        OperatorKind.DivUncheckedI64 => (long)arg0 / (long)arg1!,
        OperatorKind.MulWrappedI64 => (long)arg0 * (long)arg1!,
        OperatorKind.EqualsI64 => (long)arg0 == (long)arg1!,
        OperatorKind.LessThanI64 => (long)arg0 < (long)arg1!,

        OperatorKind.NegF32 => -(float)arg0,
        OperatorKind.AddF32 => (float)arg0 + (float)arg1!,
        OperatorKind.SubtractF32 => (float)arg0 - (float)arg1!,
        OperatorKind.DivideF32 => (float)arg0 / (float)arg1!,
        OperatorKind.MultiplyF32 => (float)arg0 * (float)arg1!,
        OperatorKind.EqualsF32 => (float)arg0 == (float)arg1!,
        OperatorKind.LessThanF32 => (float)arg0 < (float)arg1!,

        OperatorKind.NegF64 => -(double)arg0,
        OperatorKind.AddF64 => (double)arg0 + (double)arg1!,
        OperatorKind.SubtractF64 => (double)arg0 - (double)arg1!,
        OperatorKind.DivideF64 => (double)arg0 / (double)arg1!,
        OperatorKind.MultiplyF64 => (double)arg0 * (double)arg1!,
        OperatorKind.EqualsF64 => (double)arg0 == (double)arg1!,
        OperatorKind.LessThanF64 => (double)arg0 < (double)arg1!,

        OperatorKind.NotBool => !(bool)arg0,
        OperatorKind.EqualsBool => (bool)arg0 == (bool)arg1!,
    };
    
    private object EvaluateVmCall(VmCallKind vmCallKind, ImmutableArray<object> args)
    {
        switch (vmCallKind)
        {
            case VmCallKind.BufferNew:
                return new BufferValue(new object[(int)args[0]], isFrozen: false);

            case VmCallKind.BufferFreeze:
                ((BufferValue)args[0]).Freeze();
                return _unitValue;
            
            case VmCallKind.BufferAt:
            {
                var bufferValue = (BufferValue)args[0];
                return new Pointer(new PointerRoot.BufferAt(bufferValue, (int)args[1]));
            }
            
            case VmCallKind.BufferLength:
                return ((BufferValue)args[0]).Length;
            
            case VmCallKind.BufferCopy:
            {
                // fun BufferCopy[T](source: UnsafeMutBuffer[T], sourceStart: I32, 
                // target: UnsafeMutBuffer[T], targetStart: I32, length: I32);
                
                var source = ((BufferValue)args[0]).ReadOnly;
                var sourceStart = (int)args[1];

                var target = ((BufferValue)args[2]).Mutable;
                
                var targetStart = (int)args[3];
                var length = (int)args[4];

                source.Slice(sourceStart, length).CopyTo(target.AsSpan(targetStart, length));
                for (var i = targetStart; i < targetStart + length; i++)
                    target[i] = Copy(target[i]!);
                
                return _unitValue;
            }

            case VmCallKind.WriteFile:
            {
                // fun WriteFile(handle: I32, buffer: UnsafeMutBuffer[U8], start: I32, length: I32): I32;
                var handle = (int)args[0];
                var axlBuffer = ((BufferValue)args[1]).ReadOnly;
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
                // fun ReadFile(handle: I32, buffer: UnsafeMutBuffer[U8], offset: I32, count: I32): I32;
                var handle = (int)args[0];
                var offset = (int)args[2];
                var length = (int)args[3];

                var target = ((BufferValue)args[1]).Mutable;
                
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
            
            case VmCallKind.Panic:
            {
                // fun _Panic(utf8: UnsafeMutBuffer[U8], start: I32, length: I32) : Never;
                var axlBuffer = ((BufferValue)args[0]).ReadOnly;
                var start = (int)args[1];
                var length = (int)args[2];

                var utf8Bytes = CastToByteArray(axlBuffer[start..(start + length)]);
                throw new PanicException(Encoding.UTF8.GetString(utf8Bytes));
            }

            case VmCallKind.I32ToUtf8:
            case VmCallKind.I64ToUtf8:
            {
                var buffer = Encoding.UTF8.GetBytes(args[0].ToString()!);
                return new BufferValue([.. buffer.Cast<object>()], isFrozen: true);
            }

            case VmCallKind.F32ToUtf8:
            {
                var utf16Str = ((float)args[0]).ToString(CultureInfo.InvariantCulture);
                var buffer = Encoding.UTF8.GetBytes(utf16Str);
                return new BufferValue([.. buffer.Cast<object>()], isFrozen: true);
            }
            case VmCallKind.F64ToUtf8:
            {
                var utf16Str = ((double)args[0]).ToString(CultureInfo.InvariantCulture);
                var buffer = Encoding.UTF8.GetBytes(utf16Str);
                return new BufferValue([.. buffer.Cast<object>()], isFrozen: true);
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