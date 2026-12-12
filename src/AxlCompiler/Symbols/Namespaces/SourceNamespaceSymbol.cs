using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Binding;
using AxlCompiler.Binding.Scopes;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

// Because root is created as SourceNamespaceSymbol as well, we need
// to pass compilation and owner separately and cannot derive it from
// scope. Otherwise, asking the GlobalScope for it starts an infinite loop :/.
public sealed class SourceNamespaceSymbol(Compilation compilation, NamespaceDeclaration declaration, Symbol? owner, bool isRoot)
    : NamespaceSymbol(compilation, isRoot ? "<root>" : declaration.Name, owner, isRoot)
{
    private readonly BinderSideEffects _sideEffects = new();
    private bool _isBindingMembers = false;

    public NamespaceDeclaration Declaration { get; } = declaration;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax =>
        [.. Declaration.SyntaxTrees.Select(tree => tree.FileSyntax)];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [.. Declaration.NameTokens];

    /// <summary>
    ///     A source declared namespace is nameable, only if
    ///     it is not the root.
    /// </summary>
    public override bool CanBeReferencedByName => !IsRoot;


    public override ImmutableArray<Symbol> DeclaredMembers
    {
        get
        {
            if (!field.IsDefault) return field;

            if (_isBindingMembers)
                throw new CycleException();
            _isBindingMembers = true;

            // Global scope already sees root namespace.
            var binder = new Binder(Compilation, _sideEffects);

            field =
            [
                .. Declaration.MemberRoots.SelectMany(memberRoot => binder.BindNamespaceFile(this, memberRoot)),
                .. Declaration.Children.Select(decl => binder.BindNamespaceDeclaration(this, decl)),
            ];

            _isBindingMembers = false;

            binder.CheckDuplicateDeclarations(field);

            return field;
        }
    }

    public override void Complete(BinderSideEffects sideEffects)
    {
        foreach (var member in DeclaredMembers)
            member.Complete(sideEffects);

        sideEffects.MergeWith(_sideEffects);
    }
}