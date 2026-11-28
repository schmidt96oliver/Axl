using System.Collections.Immutable;
using AxlCompiler.Binding;
using AxlCompiler.Binding.Scopes;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public sealed class SourceInitFunDefinition(
    Compilation compilation,
    Scope enclosingScope,
    InitDeclSyntax declarationSyntax)
    : FunDefinition(compilation, name: declarationSyntax.InitToken.Kind is TokenKind.UnderscoreInitKw
        ? "_<init>" : "<init>", FunRole.Init, enclosingScope.Owner)
{
    private readonly BinderSideEffects _sideEffects = new();
    private bool _isBindingParameters = false;
    private bool _isBindingBody = false;

    public override Symbol Owner { get; } = enclosingScope.Owner;

    public InitDeclSyntax DeclarationSyntax { get; } = declarationSyntax;

    /// <inheritdoc />
    public override bool CanBeReferencedByName => false;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [DeclarationSyntax];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [DeclarationSyntax.InitToken];

    /// <inheritdoc />
    public override int Arity => DeclarationSyntax.ParameterList.Parameters.Count();

    /// <inheritdoc />
    public override TypeSymbol ReturnType => Compilation.BaseLibrary.Unit;

    /// <inheritdoc />
    public override bool IsReturnMut => false;


    /// <inheritdoc />
    public override ImmutableArray<ParameterSymbol> Parameters
    {
        get
        {
            if (field.IsDefault)
            {
                if (_isBindingParameters)
                    throw new CycleException();
                _isBindingParameters = true;

                var binder = MakeSignatureBinder();
                field = binder.BindParameters(DeclarationSyntax.ParameterList);

                _isBindingParameters = false;
            }

            return field;
        }
    }


    /// <inheritdoc />
    public override ParameterSymbol SelfParameter
    {
        get
        {
            if (field is null)
            {
                if (Owner is not NamedTypeSymbol { Definition: SourceStructOrClassDefinition } type)
                    throw new InvalidOperationException("Init is only valid on struct and class.");
                var definition = new ParameterDefinition(Names.Self, owner: Identity,
                    type, isMut: type.Definition is StructDefinition, isSelf: true);
                field = definition.Identity;
            }

            return field;
        }
    }

    /// <inheritdoc />
    public override FunBody Body
    {
        get
        {
            if (field.Value is null)
            {
                if (_isBindingBody)
                    throw new CycleException();
                _isBindingBody = true;

                field = MakeSignatureBinder()
                    .EnterFunBody()
                    .BindBlock(DeclarationSyntax.Body);

                _isBindingBody = false;
            }

            return field;
        }
    }

    private Binder MakeSignatureBinder()
        => new(new FunSignatureScope(enclosingScope.WithOwner(Identity)), _sideEffects);

    /// <inheritdoc />
    public override void Complete(BinderSideEffects sideEffects)
    {
        _ = Parameters;
        _ = SelfParameter;
        _ = Body;

        sideEffects.MergeWith(_sideEffects);
    }
}