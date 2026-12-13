using System.Collections.Immutable;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Mir;
using AxlCompiler.Syntax;

namespace AxlCompiler.Symbols;

public class MagicFunDefinition(Compilation compilation, string name, Magic magic) :
    FunDefinition(compilation, name, FunRole.Magic, owner: null)
{
    private ImmutableArray<TypeParameterSymbol>? _typeParameters;
    private ImmutableArray<ParameterSymbol>? _parameters;
    private TypeSymbol? _returnType;
    private bool? _isMutReturn;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [];

    /// <inheritdoc />
    public override int Arity => Parameters.Length;

    /// <inheritdoc />
    public override ImmutableArray<ParameterSymbol> Parameters
        => _parameters ?? throw new InvalidOperationException("Signature not set.");

    /// <inheritdoc />
    public override ParameterSymbol? SelfParameter => null;

    /// <inheritdoc />
    public override TypeSymbol ReturnType 
        => _returnType ?? throw new InvalidOperationException("Signature not set.");

    /// <inheritdoc />
    public override bool IsReturnMut => _isMutReturn ?? throw new InvalidOperationException("Signature not set.");

    /// <inheritdoc />
    public override bool HasBody => false;

    /// <inheritdoc />
    public override BoundBody? Body => null;

    public Magic Magic { get; } = magic;

    /// <inheritdoc />
    public override ImmutableArray<TypeParameterSymbol> TypeParameters
        => _typeParameters ?? throw new InvalidOperationException("Type parameters not set.");

    /// <inheritdoc />
    protected override FunSymbol Create(Symbol? owner, ImmutableArray<TypeSymbol>? typeArguments)
    {
        if (_typeParameters is null && typeArguments is {}) 
            throw new InvalidOperationException("Type parameters not set.");
        return base.Create(owner, typeArguments);
    }

    internal void SetTypeParameters(ImmutableArray<TypeParameterSymbol> typeParameters)
    {
        Guard.IsState(_typeParameters is null);
        _typeParameters = typeParameters;
    }
    
    internal void SetSignature(ImmutableArray<ParameterSymbol> parameters, TypeSymbol returnType, bool isMutReturn = false)
    {
        Guard.IsState(_parameters is null && _returnType is null);
        _parameters = parameters;
        _returnType = returnType;
        _isMutReturn = isMutReturn;
    }

    public static FunSymbol SingleParam(Compilation compilation, string name, Magic magic, string parameterName, TypeSymbol parameterType, TypeSymbol returnType)
    {
        var definition = new MagicFunDefinition(compilation, name, magic);
        definition.SetTypeParameters([]);
        definition.SetSignature([
            new ParameterDefinition(parameterName, definition.Identity, parameterType).Identity
        ], returnType);

        return definition.Identity;
    }

    public static FunSymbol SingleParam(Compilation compilation, string name, Magic magic, TypeSymbol parameterType, TypeSymbol returnType)
        => SingleParam(compilation, name, magic, "a", parameterType, returnType);
    
    public static FunSymbol Unary(Compilation compilation, string name, Magic magic, TypeSymbol type)
        => SingleParam(compilation, name, magic, "a", type, type);
    
    public static FunSymbol Binary(Compilation compilation, string name, Magic magic, TypeSymbol type, TypeSymbol returnType)
    {
        var definition = new MagicFunDefinition(compilation, name, magic);
        definition.SetTypeParameters([]);
        definition.SetSignature([
            new ParameterDefinition("a", definition.Identity, type).Identity,
            new ParameterDefinition("b", definition.Identity, type).Identity
        ], returnType);

        return definition.Identity;
    }

    public static FunSymbol Binary(Compilation compilation, string name, Magic magic, TypeSymbol type)
        => Binary(compilation, name, magic, type, type);

    public static FunSymbol Comparison(Compilation compilation, string name, Magic magic,
        TypeSymbol type)
        => Binary(compilation, name, magic, type, returnType: compilation.BaseLibrary.Bool);
}