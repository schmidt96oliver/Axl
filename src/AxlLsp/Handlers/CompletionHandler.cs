using System.Collections.Immutable;
using AxlCompiler;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Symbols;
using AxlCompiler.Syntax;
using AxlCompiler.Syntax.Tree;
using AxlCompiler.Text;
using AxlLsp.Projects;
using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Document;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using OmniSharp.Extensions.LanguageServer.Protocol.Server;

namespace AxlLsp.Handlers;

public sealed class CompletionHandler(ILanguageServerFacade facade) : CompletionHandlerBase
{
    private bool IsRider => facade.Client.ClientSettings.ClientInfo?.Name.Contains("Rider") == true;

    /// <inheritdoc />
    protected override CompletionRegistrationOptions CreateRegistrationOptions(CompletionCapability capability,
        ClientCapabilities clientCapabilities)
    {
        return new CompletionRegistrationOptions
        {
            DocumentSelector = TextDocumentSelector.ForAxlAndTaxl,
            TriggerCharacters = new Container<string>(".", "@", "~"),
        };
    }

    /// <inheritdoc />
    public override Task<CompletionList> Handle(CompletionParams request, CancellationToken cancellationToken)
    {
        var axlLocation = ProjectStore.TryMapToAxl(request);
        if (axlLocation is null)
            return Task.FromResult(new CompletionList([]));

        var isTaxl = Path.GetExtension(request.TextDocument.Uri.GetFileSystemPath()) is ".taxl";
        var items = GetCompletionItems(axlLocation.Location, axlLocation.Compilation, isRider: IsRider, isTaxl: isTaxl);
        return Task.FromResult(new CompletionList(items));
    }

    /// <inheritdoc />
    public override Task<CompletionItem> Handle(CompletionItem request, CancellationToken cancellationToken)
    {
        return Task.FromResult(request);
    }

    /// <param name="excludeReferencedCompilations">
    ///     If <c>true</c>, only shows completion items that belong to <paramref name="compilation" />.
    ///     Used mainly for testing.
    /// </param>
    internal static IEnumerable<CompletionItem> GetCompletionItems(SourceLocation at, Compilation compilation,
        bool excludeReferencedCompilations = false, bool isRider = false, bool isTaxl = false)
    {
        var context = SyntaxContext.At(at, compilation);

        if (context.IsInsideComment && isTaxl)
        {
            foreach (var item in TaxlComment(context))
                yield return item;
        }
        
        // Nothing to show
        if (context.IsInsideComment || context.IsInsideString)
            yield break;

        if (context.Continuations.Contains(TokenKind.Identifier) || context.Continuations.Contains(TokenKind.MagicIdentifier))
        {
            if (context.TargetToken?.Parent is ArgListSyntax argList)
            {
                // We are at the beginning of an argument, so add named arguments.
                var items = NamedArgumentItems(context, argList, out var acceptOtherItems);
                foreach (var item in items)
                    yield return item;
                if (!acceptOtherItems) yield break;
            }
            
            var symbolsByName = compilation.SemanticModel.VisibleSymbolsAtUnmapped(at)
                .Where(s => !excludeReferencedCompilations ||
                            !compilation.ReferencedCompilations.Contains(s.Compilation))
                .GroupBy(s => s.Name);
            foreach (var symbolGrp in symbolsByName)
            {
                if (MaybeMake(symbolGrp.Key, [.. symbolGrp], context, isRider) is { } item)
                    yield return item;
            }
        }

        // Magic identifier don't contribute keywords
        if (context.IsInMagicIdentifier)
            yield break;

        foreach (var kw in context.Continuations.GetKinds().Where(SyntaxFacts.IsKeyword))
        {
            if (MaybeMake(kw, context, isRider) is { } item)
                yield return item;
        }
    }


    private static IEnumerable<CompletionItem> TaxlComment(SyntaxContext context)
    {
        // !!! Also update TaxlFile !!!

        if (IsValidStart("//@"))
        {
            yield return new CompletionItem { Label = "run", Kind = CompletionItemKind.Keyword };
            yield return new CompletionItem { Label = "check", Kind = CompletionItemKind.Keyword };
            yield return new CompletionItem { Label = "build", Kind = CompletionItemKind.Keyword };
            yield return new CompletionItem { Label = "ignore-global-diagnostics", Kind = CompletionItemKind.Keyword };
            yield return new CompletionItem { Label = "internals-visible", Kind = CompletionItemKind.Keyword };
            yield return new CompletionItem { Label = "panic ", Kind = CompletionItemKind.Keyword, };
            yield return new CompletionItem { Label = "fuel ", Kind = CompletionItemKind.Keyword, };
        }

        if (IsValidStart("//~"))
        {
            yield return new CompletionItem { Label = "error ", Kind = CompletionItemKind.Keyword };
            yield return new CompletionItem { Label = "lint ", Kind = CompletionItemKind.Keyword };
        }

        if (context.LeftToken is { } && context.LeftToken.Text.StartsWith("//~error "))
        {
            foreach (var errorId in AxlCompiler.Diagnostics.Diagnostic.AllErrorIds)
                yield return new CompletionItem { Label = errorId, Kind = CompletionItemKind.EnumMember };
        }
        if (context.LeftToken is { } && context.LeftToken.Text.StartsWith("//~lint "))
        {
            foreach (var errorId in AxlCompiler.Diagnostics.Diagnostic.AllLintIds)
                yield return new CompletionItem { Label = errorId, Kind = CompletionItemKind.EnumMember };
        }

        bool IsValidStart(string expectedStart)
            => context.LeftToken is { } && context.LeftToken.Text.StartsWith(expectedStart)
                                        && !context.LeftToken.Text.ContainsAnyWhiteSpace();
    }

    private static IEnumerable<CompletionItem> NamedArgumentItems(SyntaxContext context, ArgListSyntax argListSyntax, out bool acceptOtherItems)
    {
        if (argListSyntax.Parent is not CallExprSyntax callSyntax)
        {
            acceptOtherItems = true;
            return [];
        }

        var argumentSyntax = argListSyntax.Arguments.ToImmutableArray();
        var seenNames = argumentSyntax.Select(a => a.Name?.Text.ToString() ?? "").ToHashSet();
        
        var firstNamedArg = argumentSyntax.FindFirstIndex(a => a.IsNamed);
        var position = argListSyntax.Children
            .Where(e => e is Token { Kind: TokenKind.Comma })
            .Count(e => e.Location.Start >= context.TargetToken?.Location.Start);

        // Filter any other completions, if this argument must be named
        acceptOtherItems = firstNamedArg < 0 || position <= firstNamedArg;
        
        var parameters = context.SemanticModel.BoundNodeFor(callSyntax) switch
        {
            BoundCall call => call.Fun.Parameters,
            BoundTypeInit typeInit => typeInit.InitFun.Parameters,
            BoundCallError error => [.. error.Candidates.SelectMany(c => c.Parameters)],
            _ => []
        };
        
        return parameters.Select(p => p.Name)
            .Distinct()
            .Where(name => !seenNames.Contains(name))
            .Select(name => new CompletionItem
            {
                Label = $"{name} = ",
                Kind = CompletionItemKind.Field,
                SortText = "00",
            });
    }
    
    private static CompletionItem? MaybeMake(string name, ImmutableArray<Symbol> symbols, SyntaxContext context,
        bool isRider)
    {
        // Magic identifiers only return annotations
        if (context.IsInMagicIdentifier)
        {
            return symbols is [AnnotationSymbol]
                ? MakeAnnotationItem(name)
                : null;
        }
        
        if (symbols.All(s => s is FunSymbol))
            return MakeFunItem(name, [.. symbols.Cast<FunSymbol>()]);
        if (symbols.All(s => s is TypeSymbol))
            return MakeTypeItem(name, [.. symbols.Cast<TypeSymbol>()], context, isRider);

        if (symbols.Length != 1) return null;

        return symbols[0] switch
        {
            FieldSymbol field => MakeFieldItem(name, field),
            LocalSymbol local => MakeLocalItem(name, local, isRider),
            ConstSymbol constSymbol => MakeConstItem(name, constSymbol),
            NamespaceSymbol => MakeNamespaceItem(name, isRider),
            VariantSymbol => new CompletionItem
            {
                Label = name,
                Kind = CompletionItemKind.EnumMember,
            },

            AnnotationSymbol => null,   // Annotation only, when we are in a magic identifier
            TypeSymbol => null,
            FunSymbol => null
        };
    }

    private static CompletionItem MakeAnnotationItem(string name)
    {
        return new CompletionItem
        {
            Label = name,
            Kind = CompletionItemKind.Value,
        };
    }

    private static CompletionItem MakeFunItem(string name, ImmutableArray<FunSymbol> symbols)
    {
        if (symbols.Length > 1)
        {
            return new CompletionItem
            {
                Label = name,
                Kind = CompletionItemKind.Function,
                InsertText = $"{name}($0)",
                InsertTextFormat = InsertTextFormat.Snippet,

                LabelDetails = new CompletionItemLabelDetails
                {
                    Detail = $"+{symbols.Length - 1} overload" + (symbols.Length != 2 ? "s" : ""),
                    Description = null
                }
            };
        }

        return new CompletionItem
        {
            Label = name,
            Kind = symbols[0].IsStatic ? CompletionItemKind.Function : CompletionItemKind.Method,
            InsertText = $"{name}($0)",
            InsertTextFormat = InsertTextFormat.Snippet,

            LabelDetails = new CompletionItemLabelDetails
            {
                Detail = TypeParamText(symbols[0]) + ParamListText(symbols[0]),
                Description = symbols[0].ReturnType.Name
            }
        };

        string TypeParamText(FunSymbol symbol)
        {
            return symbol.TypeParameters.Length > 0
                ? $"[{string.Join(", ", symbol.TypeParameters.Select(t => t.Name))}]"
                : "";
        }

        string ParamListText(FunSymbol symbol)
        {
            return $"({string.Join(", ", symbol.Parameters.Select(ParamText))})";
        }

        string ParamText(ParameterSymbol param)
        {
            return param.IsMut
                ? $"{param.Name}: mut {param.Type.Name}"
                : $"{param.Name}: {param.Type.Name}";
        }
    }

    private static CompletionItem MakeTypeItem(string name, ImmutableArray<TypeSymbol> symbols, SyntaxContext context,
        bool isRider)
    {
        // Insert brackets only for type positions, because in expression position
        // the user might want to use inference.
        var insertBrackets = symbols.All(t => t.TypeParameters.Length > 0) &&
                             context.TargetToken?.Ancestors().Any(p =>
                                 p is TypeAnnotationClauseSyntax or ReturnTypeAnnotationSyntax) == true;

        var kind = isRider ? CompletionItemKind.Class :
            symbols.All(s => s is NamedTypeSymbol { Definition: ClassDefinition }) ? CompletionItemKind.Class :
            symbols.All(s => s is NamedTypeSymbol { Definition: StructDefinition }) ? CompletionItemKind.Struct :
            symbols.All(s => s is NamedTypeSymbol { Definition: EnumDefinition }) ? CompletionItemKind.Enum :
            symbols.All(s => s is TypeParameterSymbol) ? CompletionItemKind.TypeParameter : CompletionItemKind.Text;

        if (symbols.Length > 1)
        {
            return new CompletionItem
            {
                Label = name,
                Kind = kind,
                InsertText = insertBrackets ? $"{name}[$0]" : name,
                InsertTextFormat = InsertTextFormat.Snippet,

                LabelDetails = new CompletionItemLabelDetails
                {
                    Detail = $"+{symbols.Length - 1} variant" + (symbols.Length != 2 ? "s" : ""),
                    Description = null
                }
            };
        }

        return new CompletionItem
        {
            Label = name,
            Kind = kind,
            InsertText = insertBrackets ? $"{name}[$0]" : name,
            InsertTextFormat = InsertTextFormat.Snippet,

            LabelDetails = new CompletionItemLabelDetails
            {
                Detail = symbols[0].TypeParameters.Length > 0
                    ? $"[{string.Join(", ", symbols[0].TypeParameters.Select(t => t.Name))}]"
                    : null,
                Description = null
            }
        };
    }

    private static CompletionItem MakeNamespaceItem(string name, bool isRider)
    {
        return new CompletionItem
        {
            Label = name,
            Kind = isRider ? CompletionItemKind.Struct : CompletionItemKind.Module
        };
    }

    private static CompletionItem MakeLocalItem(string name, LocalSymbol symbol, bool isRider)
    {
        return new CompletionItem
        {
            Label = name,
            Kind = symbol is ParameterSymbol && isRider
                ? CompletionItemKind.TypeParameter
                : CompletionItemKind.Variable,
            LabelDetails = new CompletionItemLabelDetails
            {
                Detail = null,
                Description = symbol is ParameterSymbol { IsMut: true }
                    ? $"mut {symbol.Type.Name}"
                    : $"{symbol.Type.Name}"
            }
        };
    }

    private static CompletionItem MakeFieldItem(string name, FieldSymbol symbol)
    {
        return new CompletionItem
        {
            Label = name,
            Kind = CompletionItemKind.Field,
            LabelDetails = new CompletionItemLabelDetails
            {
                Detail = null,
                Description = $"{symbol.Type.Name}"
            }
        };
    }

    private static CompletionItem MakeConstItem(string name, ConstSymbol symbol)
    {
        return new CompletionItem
        {
            Label = name,
            Kind = CompletionItemKind.Constant,
            LabelDetails = new CompletionItemLabelDetails
            {
                Detail = null,
                Description = $"{symbol.Type.Name}"
            }
        };
    }

    private static CompletionItem? MaybeMake(TokenKind keywordKind, SyntaxContext context, bool isRider)
    {
        if (keywordKind is TokenKind.MutKw && !IsMutValid(context))
            return null;
        if (keywordKind is TokenKind.StaticKw && !IsStaticValid(context))
            return null;
        if (keywordKind is TokenKind.SelfKw && !IsSelfValid(context))
            return null;
        if (keywordKind is TokenKind.BreakKw or TokenKind.ContinueKw && !IsBreakOrContinueValid(context))
            return null;
        if (keywordKind is TokenKind.ReturnKw && !IsReturnValid(context))
            return null;

        return new CompletionItem
        {
            Label = SyntaxFacts.GetText(keywordKind) ?? "??",
            Kind = isRider ? CompletionItemKind.Event : CompletionItemKind.Keyword
        };
    }

    private static bool IsMutValid(SyntaxContext context)
    {
        // `mut` can start a `mut fun` at declaration level
        // or `mut` argument, parameter, return or expression body on expression level.

        if (context.TargetToken is null)
        {
            // File level, where it is never valid.
            return false;
        }

        var contextNode = context.TargetToken?.Ancestors().FirstOrDefault(n => n is
            ArgListSyntax or ParamListSyntax or ReturnTypeAnnotationSyntax or
            FunBodySyntax { IsExpressionBodied: true } or ReturnExprSyntax or
            StructOrClassDeclSyntax);

        return contextNode is StructOrClassDeclSyntax { StructOrClassKw.Kind: TokenKind.StructKw }
            or not StructOrClassDeclSyntax and not null;
    }

    private static bool IsStaticValid(SyntaxContext context)
    {
        return context.TargetToken?.Ancestors().OfType<StructOrClassDeclSyntax>().Any() == true;
    }

    private static bool IsSelfValid(SyntaxContext context)
    {
        var scope = context.Compilation.SemanticModel.TryScopeAtUnmapped(context.SyntaxTree, context.Caret);
        return scope?.InstanceType is not null;
    }

    private static bool IsBreakOrContinueValid(SyntaxContext context)
    {
        var scope = context.Compilation.SemanticModel.TryScopeAtUnmapped(context.SyntaxTree, context.Caret);
        return scope?.IsInsideLoop == true;
    }

    private static bool IsReturnValid(SyntaxContext context)
    {
        return context.TargetToken?.Ancestors().OfType<ConstDeclSyntax>().Any() is not true;
    }
}