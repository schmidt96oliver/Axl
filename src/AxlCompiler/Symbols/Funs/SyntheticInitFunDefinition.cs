using System.Collections.Immutable;
using AxlCompiler.Binding;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Diagnostics;
using AxlCompiler.Syntax.Tree;

namespace AxlCompiler.Symbols;

public sealed class SyntheticInitFunDefinition(
    TypeSymbol type,
    InitDeclSyntax declarationSyntax)
    : InitFunDefinition(type, declarationSyntax)
{
    private readonly BinderSideEffects _sideEffects = new();

    public override TypeSymbol Owner { get; } = type;

    private ImmutableArray<FieldSymbol> Fields
    {
        get
        {
            if (field.IsDefault)
                field = [.. Owner.DeclaredMembers.OfType<FieldSymbol>()];

            return field;
        }
    }

    /// <inheritdoc />
    public override int Arity => (DeclarationSyntax.Parent as StructOrClassBodySyntax)?
                                 .Children.OfType<FieldDeclSyntax>().Count()
                                 ?? throw new InvalidOperationException();

    /// <inheritdoc />
    public override ImmutableArray<AnnotationSymbol> Annotations => [];
    
    /// <inheritdoc />
    public override ImmutableArray<ParameterSymbol> Parameters
    {
        get
        {
            if (field.IsDefault)
            {
                if (!Identity.IsInternal)
                {
                    var internalFields = Fields.Where(f => f.IsInternal).ToImmutableArray();
                    if (internalFields.Length > 0)
                    {
                        _sideEffects.DiagnosticBag.ReportError(new Diagnostic.InitExposesInternalFields(
                            this, internalFields));
                    }
                }
                
                field =
                [
                    .. Fields.Select(f => new ParameterDefinition(
                        f.Name,
                        owner: this.Identity,
                        type: f.Type,
                        isMut: false,
                        isSelf: false
                    ).Identity),
                ];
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
                var self = new BoundLocal(SelfParameter);
                var assigns = Fields.Zip(Parameters).Select(fieldAndParam => new BoundAssign(
                    target: new BoundField(self, fieldAndParam.First),
                    value: new BoundLocal(fieldAndParam.Second),
                    type: Compilation.BaseLibrary.Unit));
                field = new BoundBlock([.. assigns], Compilation.BaseLibrary.Unit);
            }

            return field;
        }
    }

    /// <inheritdoc />
    public override void Complete(BinderSideEffects sideEffects)
    {
        _ = Parameters;
        sideEffects.MergeWith(_sideEffects);
    }
}