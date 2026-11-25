using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using AxlCompiler.Diagnostics;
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
}

/// <summary>
/// The `Base.Range` type with its `Start: I32` and `End: I32` fields.
/// <paramref name="Type"/> is never error.
/// </summary>
public sealed record RangeTypeInfo(TypeSymbol Type, FieldSymbol StartField, FieldSymbol EndField);

public sealed record StringTypeInfo(TypeSymbol Type, FieldSymbol Utf8Field);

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
    
    public static readonly ImmutableHashSet<string> KnownPrimitives =
    [
        "Base.Bool",
        "Base.U8",
        "Base.I32",
        "Base.I64",
        "Base.F32",
        "Base.F64",
        "Base.Never",
        "Base._Vm.UnsafeMutBuffer[T]"
    ];
    
    public static readonly FrozenDictionary<string, Intrinsic> KnownIntrinsics = new Dictionary<string, Intrinsic>
    {
        // --- Vm calls
        ["Base._Vm.Panic"] = Intrinsic.Panic,
        ["Base._Vm.BufferNew[T]"] = Intrinsic.BufferNew,
        ["Base._Vm.BufferAt[T]"] = Intrinsic.BufferAt,
        ["Base._Vm.BufferLength[T]"] = Intrinsic.BufferLength,
        ["Base._Vm.BufferCopy[T]"] = Intrinsic.BufferCopy,
        ["Base._Vm.BufferFreeze[T]"] = Intrinsic.BufferFreeze,
        
        ["Base._Vm.WriteFile"] = Intrinsic.WriteFile,
        ["Base._Vm.ReadFile"] = Intrinsic.ReadFile,
        
        ["Base._Vm.I32ToUtf8"] = Intrinsic.I32ToUtf8,
        ["Base._Vm.I64ToUtf8"] = Intrinsic.I64ToUtf8,
        ["Base._Vm.F32ToUtf8"] = Intrinsic.F32ToUtf8,
        ["Base._Vm.F64ToUtf8"] = Intrinsic.F64ToUtf8,
        
        // --- Intrinsic operators
        ["Base.Bool.!"] = Intrinsic.NotBool,
        ["Base.Bool.=="] = Intrinsic.EqualsBool,
        
        ["Base.U8.ToI32"] = Intrinsic.WidenU8ToI32,
        ["Base.U8.TruncateFromI32"] = Intrinsic.TruncateI32ToU8,
        
        ["Base.I32.AddWrapped"] = Intrinsic.AddWrappedI32,
        ["Base.I32.SubWrapped"] = Intrinsic.SubWrappedI32,
        ["Base.I32.MulWrapped"] = Intrinsic.MulWrappedI32,
        ["Base.I32.DivUnchecked"] = Intrinsic.DivUncheckedI32,
        ["Base.I32.<"] = Intrinsic.LessThanI32,
        ["Base.I32.=="] = Intrinsic.EqualsI32,
        
        ["Base.I64.AddWrapped"] = Intrinsic.AddWrappedI64,
        ["Base.I64.SubWrapped"] = Intrinsic.SubWrappedI64,
        ["Base.I64.MulWrapped"] = Intrinsic.MulWrappedI64,
        ["Base.I64.DivUnchecked"] = Intrinsic.DivUncheckedI64,
        ["Base.I64.<"] = Intrinsic.LessThanI64,
        ["Base.I64.=="] = Intrinsic.EqualsI64,
        
        ["Base.F32.Negate"] = Intrinsic.NegF32,
        ["Base.F32.+"] = Intrinsic.AddF32,
        ["Base.F32.-"] = Intrinsic.SubF32,
        ["Base.F32.*"] = Intrinsic.MulF32,
        ["Base.F32./"] = Intrinsic.DivF32,
        ["Base.F32.<"] = Intrinsic.LessThanF32,
        ["Base.F32.=="] = Intrinsic.EqualsF32,
        
        ["Base.F64.Negate"] = Intrinsic.NegF64,
        ["Base.F64.+"] = Intrinsic.AddF64,
        ["Base.F64.-"] = Intrinsic.SubF64,
        ["Base.F64.*"] = Intrinsic.MulF64,
        ["Base.F64./"] = Intrinsic.DivF64,
        ["Base.F64.<"] = Intrinsic.LessThanF64,
        ["Base.F64.=="] = Intrinsic.EqualsF64,
    }.ToFrozenDictionary();
    
    
    private readonly Dictionary<KnownName, TypeSymbol> _baseTypes = [];
    private readonly DiagnosticBag _diagnosticBag = new();

    public ErrorTypeSymbol Error { get; } = new(compilation);


    public NamespaceSymbol BaseNamespace
    {
        get
        {
            if (field is not null)
                return field;

            var lookupResult = compilation.RootNamespace.LookupMembers(Names.BaseNamespace)
                .Concat(compilation
                    .ReferencedCompilations
                    .SelectMany(c => c.RootNamespace.LookupMembers(Names.BaseNamespace)))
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
                    _diagnosticBag.ReportError(new Diagnostic.CannotFindBaseType(KnownName.UnsafeMutBuffer_T, [buffer]));
                    field = Error;
                    return field;
                }

                field = buffer.Specialize([U8]);
            }

            return field;
        }
    }

    private bool _hasRangeInfo = false;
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

            var startField = Range.Members.OfType<FieldSymbol>().FirstOrDefault(f => f.Name is "Start");
            var endField = Range.Members.OfType<FieldSymbol>().FirstOrDefault(f => f.Name is "End");
            if (startField?.Type != I32 || endField?.Type != I32)
            {
                _diagnosticBag.ReportError(new Diagnostic.CannotFindBaseType(KnownName.Range, [Range]));
                field = null;
                return null;
            }

            field = new RangeTypeInfo(Range, startField, endField);
            return field;
        }
    }

    private bool _hasStringInfo = false;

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

            if (String.Members.OfType<FieldSymbol>().ToArray() is not [{ Name: "_utf8" } utf8Field] ||
                utf8Field.Type != UnsafeMutBufferU8)
            {
                _diagnosticBag.ReportError(new Diagnostic.CannotFindBaseType(KnownName.String, [String]));
                field = null;
                return null;
            }

            field = new StringTypeInfo(String, utf8Field);
            return field;
        }
    }
    
    public TypeSymbol DefaultIntType => I32;
    public TypeSymbol DefaultFloatType => F64;

    private TypeSymbol Get(KnownName kind)
    {
        if (_baseTypes.TryGetValue(kind, out var symbol))
            return symbol;

        var name = KnownNames[kind];
        var lookupResult = BaseNamespace.LookupMembers(name);
        if (lookupResult is [] && BaseNamespace.LookupMembers("_Vm") is [NamespaceSymbol vmNs])
            lookupResult = vmNs.LookupMembers(name);

        if (lookupResult is not [TypeSymbol single])
        {
            if (BaseNamespace is not MissingBaseNamespaceSymbol)
                _diagnosticBag.ReportError(new Diagnostic.CannotFindBaseType(kind, lookupResult));
            _baseTypes[kind] = Error;
            return Error;
        }

        symbol = single;
        _baseTypes[kind] = symbol;
        return symbol;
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