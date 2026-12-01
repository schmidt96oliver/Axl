using System.Collections.Immutable;
using AxlCompiler.Binding;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Binding.Scopes;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public sealed class SourceFunDefinition(
    FunDeclSyntax declarationSyntax,
    Scope enclosingScope,
    FunRole role)
    : FunDefinition(enclosingScope.Compilation, declarationSyntax.Name.Text.ToString(), role,
        owner: enclosingScope.Owner)
{
    public FunDeclSyntax DeclarationSyntax { get; } = declarationSyntax;

    private readonly BinderSideEffects _sideEffects = new();
    private bool _isBindingTypeParameters = false;
    private bool _isBindingParameters = false;
    private bool _isBindingReturnType = false;
    private bool _isBindingBody = false;
    private bool _isSelfParameterBound = false;
    private bool _isBindingAnnotations = false;

    /// <inheritdoc />
    public override int Arity => DeclarationSyntax.ParameterList.Parameters.Count();

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [DeclarationSyntax];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [DeclarationSyntax.Name.Token];

    public override ImmutableArray<TypeParameterSymbol> TypeParameters
    {
        get
        {
            if (field.IsDefault)
            {
                if (DeclarationSyntax.TypeParameterList is null)
                {
                    field = [];
                    return field;
                }

                if (_isBindingTypeParameters)
                    throw new CycleException();
                _isBindingTypeParameters = true;

                var binder = new Binder(enclosingScope.WithOwner(Identity), _sideEffects);
                field = binder.BindTypeParameters(DeclarationSyntax.TypeParameterList);

                _isBindingTypeParameters = false;

                binder.CheckDuplicateDeclarations([.. field]);
            }

            return field;
        }
    }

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

                if (Role is FunRole.Operator)
                    binder.CheckOperatorSignature(this);
            }

            return field;
        }
    }

    /// <inheritdoc />
    public override ParameterSymbol? SelfParameter
    {
        get
        {
            if (!_isSelfParameterBound)
            {
                field = MakeSignatureBinder().BindFunSelfParameter(DeclarationSyntax, this);
                _isSelfParameterBound = true;
            }

            return field;
        }
    }

    private TypeSymbol? _returnType;
    private bool? _isReturnMut;

    public override TypeSymbol ReturnType
    {
        get
        {
            if (_returnType is null)
            {
                if (_isBindingReturnType)
                    throw new CycleException();
                _isBindingReturnType = true;

                (_returnType, _isReturnMut) = MakeSignatureBinder()
                    .BindFunReturnType(DeclarationSyntax.ReturnTypeAnnotation);

                _isBindingReturnType = false;
            }

            return _returnType;
        }
    }

    /// <inheritdoc />
    public override bool IsReturnMut
    {
        get
        {
            if (_isReturnMut is null)
            {
                if (_isBindingReturnType)
                    throw new CycleException();
                _isBindingReturnType = true;

                (_returnType, _isReturnMut) =
                    MakeSignatureBinder().BindFunReturnType(DeclarationSyntax.ReturnTypeAnnotation);

                _isBindingReturnType = false;
            }

            return _isReturnMut.Value;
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

    public override FunBody Body
    {
        get
        {
            if (field.Value is null)
            {
                if (_isBindingBody)
                    throw new CycleException();
                _isBindingBody = true;

                field = Annotations.Any(a => a == Compilation.BaseLibrary.IntrinsicAnnotation)
                    ? MakeSignatureBinder().BindIntrinsicFunBody(DeclarationSyntax.Body)
                    : MakeSignatureBinder().BindSourceFunBody(DeclarationSyntax.Body);

                _isBindingBody = false;
            }

            return field;
        }
    }

    public override void Complete(BinderSideEffects sideEffects)
    {
        _ = TypeParameters;
        _ = Parameters;
        _ = SelfParameter;
        _ = ReturnType;
        _ = Body;
        _ = Annotations;

        sideEffects.MergeWith(_sideEffects);
    }

    private Binder MakeSignatureBinder()
        => new(new FunSignatureScope(enclosingScope.WithOwner(Identity)), _sideEffects);
}