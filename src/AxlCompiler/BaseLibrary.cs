using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text;
using AxlCompiler.Binding;
using AxlCompiler.Diagnostics;
using AxlCompiler.Mir;
using AxlCompiler.Symbols;

// ReSharper disable InconsistentNaming

namespace AxlCompiler;

public enum KnownName
{
    U8,
    I32,
    I64,
    F32,
    F64,
    Bool,
    String,
    Unit,
    Never,
    UnsafeMutBuffer_T,
    Range,
    Array_T
}

/// <summary>
///     The `Base.Range` type with its `Start: I32` and `End: I32` fields.
///     <paramref name="Type" /> is never error.
/// </summary>
public sealed record RangeTypeInfo(TypeSymbol Type, FunSymbol StartAndEndInit, FieldSymbol Start, FieldSymbol End);

public sealed record StringTypeInfo(TypeSymbol Type, FieldSymbol Utf8Field, FunSymbol Concat)
{
    public ConstStructValue MakeConst(string text)
    {
        var utf8Bytes = Encoding.UTF8.GetBytes(text);
        return new ConstStructValue(new Dictionary<FieldSymbol, ConstValue>
            {
                [Utf8Field] = new ConstUnsafeMutBufferU8Value(utf8Bytes),
            }
            .ToFrozenDictionary());
    }
}

public sealed class BaseLibrary(Compilation compilation)
{
    private static readonly FrozenDictionary<KnownName, string> KnownNames = new Dictionary<KnownName, string>
    {
        [KnownName.Bool] = "Bool",
        [KnownName.String] = "String",
        [KnownName.U8] = "U8",
        [KnownName.I32] = "I32",
        [KnownName.I64] = "I64",
        [KnownName.F32] = "F32",
        [KnownName.F64] = "F64",
        [KnownName.Never] = "Never",
        [KnownName.Unit] = "Unit",
        [KnownName.Range] = "Range",
        [KnownName.UnsafeMutBuffer_T] = "_UnsafeMutBuffer",
        [KnownName.Array_T] = "Array",
    }.ToFrozenDictionary();

    
    private readonly Dictionary<KnownName, TypeSymbol> _baseTypes = [];
    private readonly DiagnosticBag _diagnosticBag = new();

    private bool _hasRangeInfo = false;

    private bool _hasStringInfo = false;

    public ErrorTypeSymbol Error { get; } = new(compilation);


    public NamespaceSymbol BaseNamespace
    {
        get
        {
            if (field is not null)
                return field;

            var lookupResult = compilation.RootNamespace.LookupMembers(Names.BaseNamespace, from: compilation)
                .Concat(compilation
                    .ReferencedCompilations
                    .SelectMany(c => c.RootNamespace.LookupMembers(Names.BaseNamespace, from: compilation)))
                .OfType<NamespaceSymbol>()
                .ToImmutableArray();
            if (lookupResult.Length != 1)
            {
                _diagnosticBag.ReportError(new Diagnostic.CannotFindBaseNamespace(lookupResult));

                if (lookupResult.Length == 0)
                {
                    field = new MissingBaseNamespaceSymbol(compilation.RootNamespace);
                    return field;
                }
            }

            field = lookupResult[0];
            return field;
        }
    }

    public ImmutableArray<FunSymbol> MagicFuns
    {
        get
        {
            if (!field.IsDefault)
                return field;

            if (BaseNamespace.Compilation != compilation)
            {
                field = BaseNamespace.Compilation.BaseLibrary.MagicFuns;
                return field;
            }
            
            field =
            [
                // --- Specials
                MagicFunDefinition.SingleParam(compilation, "@_Panic", LowererMagic.Panic, "message", String, Never),
                MagicFunDefinition.SingleParam(compilation, "@Assert", LowererMagic.Assert, "condition", Bool, Unit),
                MagicFunDefinition.SingleParam(compilation, "@Require", LowererMagic.Require, "condition", Bool, Unit),
                
                MagicFunDefinition.SingleParam(compilation, "@TypeNameOf", BinderMagic.TypeNameOf, "expression", new MagicTypeSymbol(compilation, "Any"), String),
                
                // --- Files and buffers
                MakeWriteFile(),
                MakeReadFile(),
                
                MakeNewUnfilledArray(),
                MakeArrayGetUck(),
                MakeArraySetUck(),
                MakeArrayLength(),
                MakeArrayCopy(),
                
                MakeBufferNew(),
                MakeBufferAt(),
                MakeBufferLength(),
                MakeBufferFreeze(),
                MakeBufferCopy(),
                
                // --- Int/Float conversion
                MagicFunDefinition.SingleParam(compilation, "@_U8ToI32", OperatorKind.U8ToI32, U8, returnType: I32),
                
                MagicFunDefinition.SingleParam(compilation, "@_WrapI32ToU8", OperatorKind.WrapI32ToU8, I32, returnType: U8),
                MagicFunDefinition.SingleParam(compilation, "@_I32ToI64", OperatorKind.I32ToI64, I32, returnType: I64),
                MagicFunDefinition.SingleParam(compilation, "@_I32ToF64", OperatorKind.I32ToF64, I32, returnType: F64),
                
                MagicFunDefinition.SingleParam(compilation, "@_WrapI64ToI32", OperatorKind.WrapI64ToI32, I64, returnType: I32),
                MagicFunDefinition.SingleParam(compilation, "@_RoundI64ToF32", OperatorKind.RoundI64ToF32, I64, returnType: F32),
                MagicFunDefinition.SingleParam(compilation, "@_RoundI64ToF64", OperatorKind.RoundI64ToF64, I64, returnType: F64),

                MagicFunDefinition.SingleParam(compilation, "@_TruncF64ToI64Uck", OperatorKind.TruncF64ToI64Uck, F64, returnType: I64),
                
                // --- ToString conversion
                MagicFunDefinition.SingleParam(compilation, "@_I32ToUtf8", VmCallKind.I32ToUtf8, I32, returnType: UnsafeMutBuffer(U8)),
                MagicFunDefinition.SingleParam(compilation, "@_I64ToUtf8", VmCallKind.I64ToUtf8, I64, returnType: UnsafeMutBuffer(U8)),
                MagicFunDefinition.SingleParam(compilation, "@_F32ToUtf8", VmCallKind.F32ToUtf8, F32, returnType: UnsafeMutBuffer(U8)),
                MagicFunDefinition.SingleParam(compilation, "@_F64ToUtf8", VmCallKind.F64ToUtf8, F64, returnType: UnsafeMutBuffer(U8)),
                
                // --- Bool operators
                MagicFunDefinition.Binary(compilation, "@_EqualsBool", OperatorKind.EqualsBool, Bool),
                MagicFunDefinition.Unary(compilation, "@_NotBool", OperatorKind.NotBool, Bool),
                
                // --- I32 operators
                MagicFunDefinition.Binary(compilation, "@_AddI32Ovf", OperatorWithOverflowKind.AddI32Ovf, I32),
                MagicFunDefinition.Binary(compilation, "@_SubI32Ovf", OperatorWithOverflowKind.SubI32Ovf, I32),
                MagicFunDefinition.Binary(compilation, "@_MulI32Ovf", OperatorWithOverflowKind.MulI32Ovf, I32),
                
                MagicFunDefinition.Binary(compilation, "@_AddI32Wrap", OperatorKind.AddI32Wrap, I32),
                MagicFunDefinition.Binary(compilation, "@_SubI32Wrap", OperatorKind.SubI32Wrap, I32),
                MagicFunDefinition.Binary(compilation, "@_MulI32Wrap", OperatorKind.MulI32Wrap, I32),
                MagicFunDefinition.Binary(compilation, "@_DivFloorI32Uck", OperatorKind.DivFloorI32Uck, I32),
                MagicFunDefinition.Binary(compilation, "@_ModFloorI32Uck", OperatorKind.ModFloorI32Uck, I32),
                
                MagicFunDefinition.Comparison(compilation, "@_LessThanI32", OperatorKind.LessThanI32, I32),
                MagicFunDefinition.Comparison(compilation, "@_EqualsI32", OperatorKind.EqualsI32, I32),
                
                // --- I64 operators
                MagicFunDefinition.Binary(compilation, "@_AddI64Ovf", OperatorWithOverflowKind.AddI64Ovf, I64),
                MagicFunDefinition.Binary(compilation, "@_SubI64Ovf", OperatorWithOverflowKind.SubI64Ovf, I64),
                MagicFunDefinition.Binary(compilation, "@_MulI64Ovf", OperatorWithOverflowKind.MulI64Ovf, I64),
                
                MagicFunDefinition.Binary(compilation, "@_AddI64Wrap", OperatorKind.AddI64Wrap, I64),
                MagicFunDefinition.Binary(compilation, "@_SubI64Wrap", OperatorKind.SubI64Wrap, I64),
                MagicFunDefinition.Binary(compilation, "@_MulI64Wrap", OperatorKind.MulI64Wrap, I64),
                MagicFunDefinition.Binary(compilation, "@_DivFloorI64Uck", OperatorKind.DivFloorI64Uck, I64),
                MagicFunDefinition.Binary(compilation, "@_ModFloorI64Uck", OperatorKind.ModFloorI64Uck, I64),
                
                MagicFunDefinition.Comparison(compilation, "@_LessThanI64", OperatorKind.LessThanI64, I64),
                MagicFunDefinition.Comparison(compilation, "@_EqualsI64", OperatorKind.EqualsI64, I64),
                
                // --- F32 operators
                MagicFunDefinition.Unary(compilation, "@_NegF32", OperatorKind.NegF32, F32),
                MagicFunDefinition.Binary(compilation, "@_AddF32", OperatorKind.AddF32, F32),
                MagicFunDefinition.Binary(compilation, "@_SubF32", OperatorKind.SubF32, F32),
                MagicFunDefinition.Binary(compilation, "@_MulF32", OperatorKind.MulF32, F32),
                MagicFunDefinition.Binary(compilation, "@_DivF32", OperatorKind.DivF32, F32),
                
                MagicFunDefinition.Comparison(compilation, "@_LessThanF32", OperatorKind.LessThanF32, F32),
                MagicFunDefinition.Comparison(compilation, "@_EqualsF32", OperatorKind.EqualsF32, F32),
                
                // --- F64 operators
                MagicFunDefinition.Unary(compilation, "@_NegF64", OperatorKind.NegF64, F64),
                MagicFunDefinition.Binary(compilation, "@_AddF64", OperatorKind.AddF64, F64),
                MagicFunDefinition.Binary(compilation, "@_SubF64", OperatorKind.SubF64, F64),
                MagicFunDefinition.Binary(compilation, "@_MulF64", OperatorKind.MulF64, F64),
                MagicFunDefinition.Binary(compilation, "@_DivF64", OperatorKind.DivF64, F64),
                
                MagicFunDefinition.Comparison(compilation, "@_LessThanF64", OperatorKind.LessThanF64, F64),
                MagicFunDefinition.Comparison(compilation, "@_EqualsF64", OperatorKind.EqualsF64, F64),
                
                MagicFunDefinition.Unary(compilation, "@_FloorF64", OperatorKind.FloorF64, F64),
                MagicFunDefinition.Unary(compilation, "@_CeilF64", OperatorKind.CeilF64, F64),
                MagicFunDefinition.Unary(compilation, "@_TruncF64", OperatorKind.TruncF64, F64),
                MagicFunDefinition.Unary(compilation, "@_RoundTiesEvenF64", OperatorKind.RoundTiesEvenF64, F64),
            ];
            return field;
        }
    }

    private FunSymbol MakeWriteFile()
    {
        var definition = new MagicFunDefinition(compilation, "@_WriteFile", VmCallKind.WriteFile);
        definition.SetTypeParameters([]);
        definition.SetSignature([
            new ParameterDefinition("handle", definition.Identity, I32).Identity,
            new ParameterDefinition("buffer", definition.Identity, UnsafeMutBuffer(U8)).Identity,
            new ParameterDefinition("start", definition.Identity, I32).Identity,
            new ParameterDefinition("length", definition.Identity, I32).Identity,
        ], returnType: I32);

        return definition.Identity;
    }
    
    private FunSymbol MakeReadFile()
    {
        var definition = new MagicFunDefinition(compilation, "@_ReadFile", VmCallKind.ReadFile);
        definition.SetTypeParameters([]);
        definition.SetSignature([
            new ParameterDefinition("handle", definition.Identity, I32).Identity,
            new ParameterDefinition("buffer", definition.Identity, UnsafeMutBuffer(U8)).Identity,
            new ParameterDefinition("offset", definition.Identity, I32).Identity,
            new ParameterDefinition("count", definition.Identity, I32).Identity,
        ], returnType: I32);

        return definition.Identity;
    }

    
    
    
    private FunSymbol MakeNewUnfilledArray()
    {
        // fun @_NewUnfilledArray[T](length: I32): Array[T];
        
        var definition = new MagicFunDefinition(compilation, "@_NewUnfilledArray", VmCallKind.NewUnfilledArray);
        var T = new TypeParameterSymbol("T", definition.Identity, ordinal: 0, null);
        
        definition.SetTypeParameters([T]);
        definition.SetSignature(
            parameters: [new ParameterDefinition("length", definition.Identity, I32).Identity], 
            returnType: Array(T));

        return definition.Identity;
    }
    
    private FunSymbol MakeArrayGetUck()
    {
        // fun @_ArrayGetUck[T](array: Array[T], index: I32);
        
        var definition = new MagicFunDefinition(compilation, "@_ArrayGetUck", VmCallKind.ArrayGetUck);
        var T = new TypeParameterSymbol("T", definition.Identity, ordinal: 0, null);
        
        definition.SetTypeParameters([T]);
        definition.SetSignature([
            new ParameterDefinition("array", definition.Identity, Array(T)).Identity,
            new ParameterDefinition("index", definition.Identity, I32).Identity,
        ], returnType: T, isMutReturn: false);
        
        return definition.Identity;
    }
    
    private FunSymbol MakeArraySetUck()
    {
        // fun @_ArraySetUck[T](array: Array[T], index: I32, owned value: T);
        
        var definition = new MagicFunDefinition(compilation, "@_ArraySetUck", VmCallKind.ArraySetUck);
        var T = new TypeParameterSymbol("T", definition.Identity, ordinal: 0, null);
        
        definition.SetTypeParameters([T]);
        definition.SetSignature([
            new ParameterDefinition("array", definition.Identity, Array(T), ParameterMode.Mut).Identity,
            new ParameterDefinition("index", definition.Identity, I32).Identity,
            new ParameterDefinition("value", definition.Identity, T, ParameterMode.Owned).Identity,
        ], returnType: Unit, isMutReturn: false);
        
        return definition.Identity;
    }

    private FunSymbol MakeArrayLength()
    {
        // fun @_ArrayLength[T](array: UnsafeMutBuffer[T]): I32;

        var definition = new MagicFunDefinition(compilation, "@_ArrayLength", VmCallKind.ArrayLength);
        var T = new TypeParameterSymbol("T", definition.Identity, ordinal: 0, null);

        definition.SetTypeParameters([T]);
        definition.SetSignature([
            new ParameterDefinition("array", definition.Identity, Array(T)).Identity,
        ], returnType: I32);

        return definition.Identity;
    }

    private FunSymbol MakeArrayCopy()
    {
        // fun @_ArrayCopyUck[T](source: Array[T], sourceStart: I32, mut target: Array[T], targetStart: I32, length: I32);

        var definition = new MagicFunDefinition(compilation, "@_ArrayCopyUck", VmCallKind.ArrayCopyUck);
        var T = new TypeParameterSymbol("T", definition.Identity, ordinal: 0, null);

        definition.SetTypeParameters([T]);
        definition.SetSignature([
            new ParameterDefinition("source", definition.Identity, Array(T)).Identity,
            new ParameterDefinition("sourceStart", definition.Identity, I32).Identity,
            new ParameterDefinition("target", definition.Identity, Array(T), ParameterMode.Mut).Identity,
            new ParameterDefinition("targetStart", definition.Identity, I32).Identity,
            new ParameterDefinition("length", definition.Identity, I32).Identity,
        ], returnType: Unit);

        return definition.Identity;
    }
    

    private FunSymbol MakeBufferNew()
    {
        // fun BufferNew[T](length: I32): UnsafeMutBuffer[T];

        var definition = new MagicFunDefinition(compilation, "@_BufferNew", VmCallKind.BufferNew);
        var T = new TypeParameterSymbol("T", definition.Identity, ordinal: 0, null);

        definition.SetTypeParameters([T]);
        definition.SetSignature([
            new ParameterDefinition("length", definition.Identity, I32).Identity,
        ], returnType: UnsafeMutBuffer(T));

        return definition.Identity;
    }
    
    private FunSymbol MakeBufferAt()
    {
        // fun BufferAt[T](buffer: UnsafeMutBuffer[T], index: I32): mut T;
        
        var definition = new MagicFunDefinition(compilation, "@_BufferAt", VmCallKind.BufferAt);
        var T = new TypeParameterSymbol("T", definition.Identity, ordinal: 0, null);
        
        definition.SetTypeParameters([T]);
        definition.SetSignature([
            new ParameterDefinition("buffer", definition.Identity, UnsafeMutBuffer(T)).Identity,
            new ParameterDefinition("index", definition.Identity, I32).Identity,
        ], returnType: T, isMutReturn: true);

        return definition.Identity;
    }
    
    private FunSymbol MakeBufferLength()
    {
        // fun BufferLength[T](buffer: UnsafeMutBuffer[T]): I32;
        
        var definition = new MagicFunDefinition(compilation, "@_BufferLength", VmCallKind.BufferLength);
        var T = new TypeParameterSymbol("T", definition.Identity, ordinal: 0, null);
        
        definition.SetTypeParameters([T]);
        definition.SetSignature([
            new ParameterDefinition("buffer", definition.Identity, UnsafeMutBuffer(T)).Identity,
        ], returnType: I32);

        return definition.Identity;
    }
    
    private FunSymbol MakeBufferFreeze()
    {
        // fun BufferFreeze[T](buffer: UnsafeMutBuffer[T]);
        
        var definition = new MagicFunDefinition(compilation, "@_BufferFreeze", VmCallKind.BufferFreeze);
        var T = new TypeParameterSymbol("T", definition.Identity, ordinal: 0, null);
        
        definition.SetTypeParameters([T]);
        definition.SetSignature([
            new ParameterDefinition("buffer", definition.Identity, UnsafeMutBuffer(T)).Identity,
        ], returnType: Unit);

        return definition.Identity;
    }
    
    private FunSymbol MakeBufferCopy()
    {
        // fun BufferCopy[T](source: UnsafeMutBuffer[T], sourceStart: I32, target: UnsafeMutBuffer[T], targetStart: I32, length: I32);
        
        var definition = new MagicFunDefinition(compilation, "@_BufferCopy", VmCallKind.BufferCopy);
        var T = new TypeParameterSymbol("T", definition.Identity, ordinal: 0, null);
        
        definition.SetTypeParameters([T]);
        definition.SetSignature([
            new ParameterDefinition("source", definition.Identity, UnsafeMutBuffer(T)).Identity,
            new ParameterDefinition("sourceStart", definition.Identity, I32).Identity,
            new ParameterDefinition("target", definition.Identity, UnsafeMutBuffer(T)).Identity,
            new ParameterDefinition("targetStart", definition.Identity, I32).Identity,
            new ParameterDefinition("length", definition.Identity, I32).Identity,
        ], returnType: Unit);

        return definition.Identity;
    }
    
    
    public TypeSymbol U8 => Get(KnownName.U8);
    public TypeSymbol I32 => Get(KnownName.I32);
    public TypeSymbol I64 => Get(KnownName.I64);
    public TypeSymbol F32 => Get(KnownName.F32);
    public TypeSymbol F64 => Get(KnownName.F64);
    public TypeSymbol Bool => Get(KnownName.Bool);
    public TypeSymbol String => Get(KnownName.String);
    public TypeSymbol Unit => Get(KnownName.Unit);
    public TypeSymbol Never => Get(KnownName.Never);

    public TypeSymbol Range => Get(KnownName.Range);

    public TypeSymbol UnsafeMutBuffer(TypeSymbol itemType)
    {
        var buffer = Get(KnownName.UnsafeMutBuffer_T);
        if (buffer.TypeParameters.Length != 1)
        {
            _diagnosticBag.ReportError(
                new Diagnostic.CannotFindBaseType(KnownName.UnsafeMutBuffer_T));
            return Error;
        }

        return buffer.Specialize([itemType]);
    }

    public TypeSymbol Array(TypeSymbol itemType)
    {
        var array = Get(KnownName.Array_T);
        if (array.TypeParameters.Length != 1)
        {
            _diagnosticBag.ReportError(new Diagnostic.CannotFindBaseType(KnownName.Array_T));
            return Error;
        }

        return array.Specialize([itemType]);
    }
    
    public RangeTypeInfo? RangeInfo
    {
        get
        {
            if (_hasRangeInfo) return field;
            _hasRangeInfo = true;

            if (Range is ErrorTypeSymbol)
            {
                field = null;
                return null;
            }

            var startAndEndInit = Range.DeclaredMembers
                .OfType<FunSymbol>()
                .FirstOrDefault(f => f.Role is FunRole.Init && f.Arity == 2 && f.Parameters[0].Type == I32 &&
                                     f.Parameters[1].Type == I32);
            var startField = Range.DeclaredMembers.OfType<FieldSymbol>().FirstOrDefault(f => f.Name is "Start");
            var endField = Range.DeclaredMembers.OfType<FieldSymbol>().FirstOrDefault(f => f.Name is "End");
            if (startAndEndInit is null || startField?.Type != I32 || endField?.Type != I32)
            {
                _diagnosticBag.ReportError(new Diagnostic.CannotFindBaseType(KnownName.Range));
                field = null;
                return null;
            }

            field = new RangeTypeInfo(Range, startAndEndInit, startField, endField);
            return field;
        }
    }

    public StringTypeInfo? StringInfo
    {
        get
        {
            if (_hasStringInfo)
                return field;
            _hasStringInfo = true;

            if (String is ErrorTypeSymbol)
            {
                field = null;
                return null;
            }

            if (String.DeclaredMembers.OfType<FieldSymbol>().ToArray() is not [{ Name: "_utf8" } utf8Field] ||
                utf8Field.Type != UnsafeMutBuffer(U8))
            {
                _diagnosticBag.ReportError(new Diagnostic.CannotFindBaseType(KnownName.String));
                field = null;
                return null;
            }

            if (String.DeclaredMembers.OfType<FunSymbol>().Where(f => f.Arity == 1 && f.Name == Names.StringConcatMethod).ToArray() is not 
                    [{ SelfParameter.IsMut: false, Parameters.Length: 1 } concat] ||
                concat.SelfParameter.Type != String ||
                concat.Parameters[0].Type != String || concat.Parameters[0].IsMut ||
                concat.ReturnType != String)
            {
                _diagnosticBag.ReportError(new Diagnostic.CannotFindBaseType(KnownName.String));
                field = null;
                return null;
            }

            field = new StringTypeInfo(String, utf8Field, concat);
            return field;
        }
    }

    public TypeSymbol DefaultIntType => I32;
    public TypeSymbol DefaultFloatType => F64;


    public bool IsIntegerType(TypeSymbol type)
        => type == U8 || type == I32 || type == I64;

    public bool IsFloatType(TypeSymbol type)
        => type == F32 || type == F64;
    
    
    private TypeSymbol Get(KnownName kind)
    {
        if (_baseTypes.TryGetValue(kind, out var symbol))
            return symbol;

        var name = KnownNames[kind];
        var lookupResult = BaseNamespace.DeclaredMembers.Where(s => s.Name == name).ToImmutableArray();
        if (lookupResult is not [TypeSymbol type])
        {
            if (BaseNamespace is not MissingBaseNamespaceSymbol)
                _diagnosticBag.ReportError(new Diagnostic.CannotFindBaseType(kind));
            _baseTypes[kind] = Error;
            return Error;
        }

        _baseTypes[kind] = type;
        return type;
    }


    public void Complete(DiagnosticBag diagnosticBag)
    {
        _ = BaseNamespace;
        foreach (var baseKind in KnownNames.Keys)
            _ = Get(baseKind);
        _ = RangeInfo;
        _ = StringInfo;

        diagnosticBag.AddRange(_diagnosticBag.Diagnostics);
    }
}