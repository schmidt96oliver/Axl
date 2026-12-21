using System.Collections.Immutable;
using AxlCompiler.Binding;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public sealed class StructDefinition(StructDeclSyntax declarationSyntax, Symbol owner)
    : TypeDefinition(owner.Compilation, declarationSyntax.Name.Text.ToString(), owner)
{
    private readonly BinderSideEffects _sideEffects = new();
    private bool _isBindingMembers = false;
    private bool _isBindingTypeParameters = false;
    private bool _hasCheckedMembers = false;

    public StructDeclSyntax DeclarationSyntax { get; } = declarationSyntax;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [DeclarationSyntax];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [DeclarationSyntax.Name];

    /// <inheritdoc />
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

                var binder = new Binder(Compilation, _sideEffects);
                field = binder.BindTypeParameters(DeclarationSyntax.TypeParameterList);

                _isBindingTypeParameters = false;
            }

            return field;
        }
    }

    public override bool IsNoCopy => DeclarationSyntax.NoCopyKw is { }; 
    
    public override ImmutableArray<Symbol> DeclaredMembers
    {
        get
        {
            if (field.IsDefault)
            {
                if (_isBindingMembers)
                    throw new CycleException();
                _isBindingMembers = true;

                var binder = new Binder(Compilation, _sideEffects);
                field = DeclarationSyntax.Body is { }
                    ? binder.BindAndCheckMemberDeclarations(Identity,
                        DeclarationSyntax.Body.SyntaxNodes().OfType<MemberDeclSyntax>(),
                        TypeParameters)
                    : [];
                _isBindingMembers = false;
            }

            return field;
        }
    }

    
    public override void Complete(BinderSideEffects sideEffects)
    {
        _ = TypeParameters;
        foreach (var member in DeclaredMembers)
            member.Complete(sideEffects);
        
        // Run check members here, because running it directly after member bindings
        // means, that the members property evaluates the members of this type. This
        // created weird cycle bugs. Here, it's safer.
        if (!_hasCheckedMembers)
        {
            _hasCheckedMembers = true;
            var binder = new Binder(Compilation, _sideEffects);
            binder.CheckRecursiveStructLayout(Identity);
            foreach (var field in DeclaredMembers.OfType<FieldSymbol>())
                binder.CheckFieldType(field);
        }

        sideEffects.MergeWith(_sideEffects);
    }
}