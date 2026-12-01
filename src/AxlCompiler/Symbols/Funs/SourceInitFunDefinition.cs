using System.Collections.Immutable;
using AxlCompiler.Binding;
using AxlCompiler.Binding.Scopes;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public sealed class SourceInitFunDefinition(
    Scope enclosingScope,
    InitDeclSyntax declarationSyntax)
    : InitFunDefinition(enclosingScope.Owner, declarationSyntax)
{
    private readonly BinderSideEffects _sideEffects = new();
    private bool _isBindingParameters = false;
    private bool _isBindingBody = false;
    private bool _isBindingAnnotations = false;

    /// <inheritdoc />
    public override int Arity => DeclarationSyntax.ParameterList!.Parameters.Count();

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
                field = binder.BindParameters(DeclarationSyntax.ParameterList!);

                _isBindingParameters = false;
            }

            return field;
        }
    }


    /// <inheritdoc />
    public override ImmutableArray<AnnotationSymbol> Annotations
    {
        get
        {
            if (field.IsDefault)
            {
                if (_isBindingAnnotations)
                    throw new CycleException();
                _isBindingAnnotations = true;

                field = MakeSignatureBinder().BindAnnotations([.. DeclarationSyntax.Annotations]);

                _isBindingAnnotations = false;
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
                    .BindBlock(DeclarationSyntax.Body!);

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
        _ = Annotations;

        sideEffects.MergeWith(_sideEffects);
    }
}