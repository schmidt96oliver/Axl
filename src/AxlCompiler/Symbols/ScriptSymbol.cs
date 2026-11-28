using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Binding;
using AxlCompiler.Binding.Scopes;
using AxlCompiler.Syntax;

namespace AxlCompiler.Symbols;

public class ScriptSymbol(SyntaxTree syntax, Scope enclosingScope)
    : NamespaceSymbol(enclosingScope.Compilation, "<script>", null, false)
{
    private readonly BinderSideEffects _sideEffects = new();
    private bool _isBindingMembers;
    private bool _isBindingScriptFun;
    private LazyUsingsScope? _lazyUsingsScope;

    /// <summary>
    /// Scripts members can only be referenced from inside the script, so they
    /// will effectively be internal. Return <c>true</c> means, that checks
    /// for inconsistent accessibility will be evaded.
    /// </summary>
    public override bool IsInternal => true;

    /// <inheritdoc />
    public override bool CanBeReferencedByName => false;

    /// <inheritdoc />
    public override ImmutableArray<SyntaxNode> DeclaringSyntax => [syntax.FileSyntax];

    /// <inheritdoc />
    public override ImmutableArray<Token> NameSyntax => [];

    /// <inheritdoc />
    public override ImmutableArray<Symbol> DeclaredMembers
    {
        get
        {
            if (field.IsDefault)
            {
                if (_isBindingMembers)
                    throw new CycleException();
                _isBindingMembers = true;

                var binder = new Binder(new MemberScope(enclosingScope, this), _sideEffects);
                field = binder.BindScriptMembers(syntax.FileSyntax, out _lazyUsingsScope);

                _isBindingMembers = false;

                binder.CheckDuplicateDeclarations(field);
            }

            return field;
        }
    }

    public FunSymbol Fun
    {
        get
        {
            if (field is null)
            {
                if (_isBindingScriptFun)
                    throw new CycleException();
                _isBindingScriptFun = true;

                // Trigger Member completion, so we get the usings scope
                _ = DeclaredMembers;
                Debug.Assert(_lazyUsingsScope is not null);

                field = new ScriptFunDefinition(syntax.FileSyntax, _lazyUsingsScope).Identity;

                _isBindingScriptFun = false;
            }

            return field;
        }
    }

    /// <inheritdoc />
    public override void Complete(BinderSideEffects sideEffects)
    {
        foreach (var member in DeclaredMembers)
            member.Complete(sideEffects);
        Fun.Complete(sideEffects);
        _lazyUsingsScope?.Complete(sideEffects);

        sideEffects.MergeWith(_sideEffects);
    }
}