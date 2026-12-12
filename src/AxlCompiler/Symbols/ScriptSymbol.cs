using System.Collections.Immutable;
using AxlCompiler.Binding;
using AxlCompiler.Syntax;

namespace AxlCompiler.Symbols;

public class ScriptSymbol(SyntaxTree syntax, Compilation compilation)
    : NamespaceSymbol(compilation, "<script>", null, false)
{
    private readonly BinderSideEffects _sideEffects = new();
    private bool _isBindingMembers;
    private bool _isBindingScriptFun;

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

                var binder = new Binder(Compilation, _sideEffects);
                field = binder.BindScriptMembers(this, syntax.FileSyntax);

                _isBindingMembers = false;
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

                field = new ScriptFunDefinition(syntax.FileSyntax, this).Identity;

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

        sideEffects.MergeWith(_sideEffects);
    }
}