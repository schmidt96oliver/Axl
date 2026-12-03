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
    Range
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
        return new ConstStructValue(Type,
            new Dictionary<FieldSymbol, ConstValue>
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
        [KnownName.UnsafeMutBuffer_T] = "UnsafeMutBuffer"
    }.ToFrozenDictionary();

    public static readonly FrozenDictionary<string, Intrinsic> KnownIntrinsics = new Dictionary<string, Intrinsic>
    {
        ["Base.Panic"] = SpecialIntrinsic.Panic,
        ["Base.Assert"] = SpecialIntrinsic.Assert,
        ["Base.Require"] = SpecialIntrinsic.Require,
        
        ["Base._Vm.BufferNew[T]"] = VmCallKind.BufferNew,
        ["Base._Vm.BufferAt[T]"] = VmCallKind.BufferAt,
        ["Base._Vm.BufferLength[T]"] = VmCallKind.BufferLength,
        ["Base._Vm.BufferCopy[T]"] = VmCallKind.BufferCopy,
        ["Base._Vm.BufferFreeze[T]"] = VmCallKind.BufferFreeze,

        ["Base._Vm.WriteFile"] = VmCallKind.WriteFile,
        ["Base._Vm.ReadFile"] = VmCallKind.ReadFile,

        ["Base._Vm.I32ToUtf8"] = VmCallKind.I32ToUtf8,
        ["Base._Vm.I64ToUtf8"] = VmCallKind.I64ToUtf8,
        ["Base._Vm.F32ToUtf8"] = VmCallKind.F32ToUtf8,
        ["Base._Vm.F64ToUtf8"] = VmCallKind.F64ToUtf8,

        ["Base.Bool.!"] = OperatorKind.NotBool,
        ["Base.Bool.=="] = OperatorKind.EqualsBool,

        ["Base.U8.ToI32"] = OperatorKind.U8ToI32,

        ["Base.I32.+"] = OperatorWithOverflowKind.AddI32Ovf,
        ["Base.I32.-"] = OperatorWithOverflowKind.SubI32Ovf,
        ["Base.I32.*"] = OperatorWithOverflowKind.MulI32Ovf,
        ["Base.I32.AddWrapped"] = OperatorKind.AddI32Wrap,
        ["Base.I32.SubWrapped"] = OperatorKind.SubI32Wrap,
        ["Base.I32.MulWrapped"] = OperatorKind.MulI32Wrap,
        ["Base.I32._DivFloorUck"] = OperatorKind.DivFloorI32Uck,
        ["Base.I32._ModFloorUck"] = OperatorKind.ModFloorI32Uck,
        ["Base.I32.<"] = OperatorKind.LessThanI32,
        ["Base.I32.=="] = OperatorKind.EqualsI32,
        ["Base.I32.WrapToU8"] = OperatorKind.WrapI32ToU8,
        ["Base.I32.ToF64"] = OperatorKind.I32ToF64,
        ["Base.I32.ToI64"] = OperatorKind.I32ToI64,
        
        ["Base.I64.+"] = OperatorWithOverflowKind.AddI64Ovf,
        ["Base.I64.-"] = OperatorWithOverflowKind.SubI64Ovf,
        ["Base.I64.*"] = OperatorWithOverflowKind.MulI64Ovf,
        ["Base.I64.AddWrapped"] = OperatorKind.AddI64Wrap,
        ["Base.I64.SubWrapped"] = OperatorKind.SubI64Wrap,
        ["Base.I64.MulWrapped"] = OperatorKind.MulI64Wrap,
        ["Base.I64._DivFloorUck"] = OperatorKind.DivFloorI64Uck,
        ["Base.I64._ModFloorUck"] = OperatorKind.ModFloorI64Uck,
        ["Base.I64.<"] = OperatorKind.LessThanI64,
        ["Base.I64.=="] = OperatorKind.EqualsI64,
        ["Base.I64.RoundToF64"] = OperatorKind.RoundI64ToF64,
        ["Base.I64.RoundToF32"] = OperatorKind.RoundI64ToF32,
        ["Base.I64.WrapToI32"] = OperatorKind.WrapI64ToI32,

        ["Base.F32.Negate"] = OperatorKind.NegF32,
        ["Base.F32.+"] = OperatorKind.AddF32,
        ["Base.F32.-"] = OperatorKind.SubF32,
        ["Base.F32.*"] = OperatorKind.MulF32,
        ["Base.F32./"] = OperatorKind.DivF32,
        ["Base.F32.<"] = OperatorKind.LessThanF32,
        ["Base.F32.=="] = OperatorKind.EqualsF32,

        ["Base.F64.Negate"] = OperatorKind.NegF64,
        ["Base.F64.+"] = OperatorKind.AddF64,
        ["Base.F64.-"] = OperatorKind.SubF64,
        ["Base.F64.*"] = OperatorKind.MulF64,
        ["Base.F64./"] = OperatorKind.DivF64,
        ["Base.F64.<"] = OperatorKind.LessThanF64,
        ["Base.F64.=="] = OperatorKind.EqualsF64,
        ["Base.F64.Floor"] = OperatorKind.FloorF64,
        ["Base.F64.Ceil"] = OperatorKind.CeilF64,
        ["Base.F64.Trunc"] = OperatorKind.TruncF64,
        ["Base.F64.RoundTiesEven"] = OperatorKind.RoundTiesEvenF64,
        ["Base.F64._TruncToI64Uck"] = OperatorKind.TruncF64ToI64Uck,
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


    public AnnotationSymbol IntrinsicAnnotation
    {
        get
        {
            // Annotations must live on the base library of the actual base library
            // compilation to keep identity.
            
            if (field is null)
            {
                if (BaseNamespace.Compilation == compilation)
                    field = new AnnotationSymbol(owner: BaseNamespace, "_Intrinsic", AnnotationScope.Fun);
                else
                    field = BaseNamespace.Compilation.BaseLibrary.IntrinsicAnnotation;
            }

            return field;
        }
    }

    public ImmutableArray<AnnotationSymbol> DeclaredAnnotations
        => [IntrinsicAnnotation];
    
    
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

    public TypeSymbol UnsafeMutBufferU8
    {
        get
        {
            if (field is null)
            {
                var buffer = Get(KnownName.UnsafeMutBuffer_T);
                if (buffer.TypeParameters.Length != 1)
                {
                    _diagnosticBag.ReportError(
                        new Diagnostic.CannotFindBaseType(KnownName.UnsafeMutBuffer_T));
                    field = Error;
                    return field;
                }

                field = buffer.Specialize([U8]);
            }

            return field;
        }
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
                utf8Field.Type != UnsafeMutBufferU8)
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
        if (lookupResult is [] && BaseNamespace.DeclaredMembers.Where(s => s.Name is "_Vm").ToImmutableArray() is [NamespaceSymbol vmNs])
            lookupResult = vmNs.DeclaredMembers.Where(s => s.Name == name).ToImmutableArray();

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