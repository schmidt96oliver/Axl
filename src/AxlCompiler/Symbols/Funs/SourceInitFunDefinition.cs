using System.Collections.Immutable;
using AxlCompiler.Binding;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public sealed class SourceInitFunDefinition(InitDeclSyntax declarationSyntax, Symbol owner)
    : InitFunDefinition(owner, declarationSyntax)
{
    private readonly BinderSideEffects _sideEffects = new();
    private bool _isBindingParameters = false;
    private bool _isBindingBody = false;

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

                field = new Binder(Compilation, _sideEffects).BindParameters(DeclarationSyntax.ParameterList!);

                _isBindingParameters = false;
            }

            return field;
        }
    }

    
    /// <inheritdoc />
    public override BoundBody Body
    {
        get
        {
            if (field is null)
            {
                if (_isBindingBody)
                    throw new CycleException();
                _isBindingBody = true;

                field = new Binder(Compilation, _sideEffects)
                    .BindBlockBody(DeclarationSyntax.Body!);

                _isBindingBody = false;
            }

            return field;
        }
    }

    /// <inheritdoc />
    public override void Complete(BinderSideEffects sideEffects)
    {
        _ = Parameters;
        _ = SelfParameter;
        _ = Body;

        sideEffects.MergeWith(_sideEffects);
    }
}