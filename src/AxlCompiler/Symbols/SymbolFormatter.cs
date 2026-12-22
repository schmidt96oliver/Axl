using System.Collections.Immutable;
using AxlCompiler.Binding;
using AxlCompiler.Binding.BoundTree;
using AxlCompiler.Text;

namespace AxlCompiler.Symbols;

public static class SymbolFormatter
{
    extension(Symbol symbol)
    {
        public string KindName => symbol switch
        {
            ErrorTypeSymbol => "error",

            ParameterSymbol => "parameter",
            VariableSymbol or PatternVariableSymbol => "variable",
            IterationVariableSymbol => "for variable",
            FieldSymbol => "field",
            ConstSymbol => "const",
            VariantSymbol => "variant",

            FunSymbol fun => fun.Role switch
            {
                FunRole.None => "fun",
                FunRole.Operator => "operator",
                FunRole.Init => fun.Definition is InitFunDefinition initFun
                    ? initFun.DeclarationSyntax.InitToken.Text.ToString()
                    : "init",
                FunRole.Magic => "magic",
            },

            TypeSymbol type => type switch
            {
                NamedTypeSymbol { Definition: var definition } => (definition.IsNoCopy ? "nocopy " : "") + definition switch
                {
                    StructDefinition => "struct",
                    EnumDefinition => "enum",
                },

                TypeParameterSymbol => "type parameter",
                ErrorTypeSymbol => "error",
                RefTypeSymbol refType => refType.Inner.KindName,
                MagicTypeSymbol => type.Name,
            },

            ScriptSymbol => "script",
            NamespaceSymbol => "namespace",
        };

        /// <summary>
        /// The qualified name with type parameters/arguments
        /// if generic.
        /// </summary>
        public string FullName
        {
            get
            {
                if (symbol is ErrorTypeSymbol) return "???";
                if (symbol is TypeParameterSymbol or MagicTypeSymbol) return symbol.Name;
                if (symbol is RefTypeSymbol refType) return "&" + refType.Inner.FullName;
                
                return string.Join(".", symbol.SelfAndOwners()
                    .Where(s => s.CanBeReferencedByName)
                    .Reverse()
                    .Select(s => s switch
                    {
                        TypeSymbol type => $"{type.Name}{type.TypeArguments.FullTypeListDisplayText}",
                        FunSymbol fun => $"{fun.Name}{fun.TypeArguments.FullTypeListDisplayText}",
                        _ => s.Name
                    }));
            }
        }
        
        /// <summary>
        /// The full name including symbols in the path that are not
        /// referencable by name.
        /// </summary>
        public string FullInternalName
        {
            get
            {
                if (symbol is ErrorTypeSymbol) return "???";
                if (symbol is TypeParameterSymbol or MagicTypeSymbol) return symbol.Name;
                if (symbol is RefTypeSymbol refType) return "&" + refType.Inner.FullInternalName;
                
                return string.Join(".", symbol.SelfAndOwners()
                    .Reverse()
                    .Skip(1)        // First symbol is always root or script
                    .Select(s => s switch
                    {
                        TypeSymbol type => $"{type.Name}{type.TypeArguments.FullTypeListDisplayText}",
                        FunSymbol fun => $"{fun.Name}{fun.TypeArguments.FullTypeListDisplayText}",
                        _ => s.Name
                    }));
            }
        }
        
        /// <summary>
        /// The full name, but without the symbols own type arguments.
        /// </summary>
        public string FullNameWithoutOwnTypeArgs
        {
            get
            {
                if (symbol is ErrorTypeSymbol) return "???";
                if (symbol is TypeParameterSymbol or MagicTypeSymbol) return symbol.Name;
                if (symbol is RefTypeSymbol refType) return "&" + refType.Inner.FullNameWithoutOwnTypeArgs;
                
                return string.Join(".", symbol.Owners()
                    .Where(s => s.CanBeReferencedByName)
                    .Reverse()
                    .Select(s => s switch
                    {
                        TypeSymbol type => $"{type.Name}{type.TypeArguments.FullTypeListDisplayText}",
                        FunSymbol fun => $"{fun.Name}{fun.TypeArguments.FullTypeListDisplayText}",
                        _ => s.Name
                    })
                    .Concat([symbol.Name]));
            }
        }
        
        /// <summary>
        /// A string like <c>fun 'A'</c>.
        /// </summary>
        public string ShortDisplayText => symbol switch
        {
            ErrorTypeSymbol => "error",
            MagicTypeSymbol => symbol.Name,
            ParameterSymbol parameter => $"parameter {parameter.Name}",
            VariableSymbol { Kind: VariableKind.Var } variable => $"var {variable.Name}",
            VariableSymbol { Kind: VariableKind.Let } variable => $"let {variable.Name}",
            _ => $"{symbol.KindName} '{symbol.FullName}'"
        };

        public string FullDisplayText => symbol switch
        {
            MagicTypeSymbol => symbol.Name,
            
            ParameterSymbol parameter => $"parameter {parameter.Name}: {parameter.ParameterTypeFullDisplayText}",
            VariableSymbol { Kind: VariableKind.Var } variable => $"var {variable.Name}: {variable.Type.FullName}",
            VariableSymbol variable => $"let {variable.Name}: {variable.Type.FullName}",
            PatternVariableSymbol variable => $"let {variable.Name}: {variable.Type.FullName}",
            IterationVariableSymbol iterVar => $"let {iterVar.Name}: {iterVar.Type.FullName}",
            ConstSymbol constSymbol => $"const {constSymbol.FullName}: {constSymbol.Type.FullName}",
            FieldSymbol fieldSymbol => $"field {fieldSymbol.FullName}: {fieldSymbol.Type.FullName}",
            
            NamespaceSymbol or TypeSymbol or VariantSymbol 
                => $"{symbol.KindName} {symbol.FullName}",
            
            FunSymbol fun => $"{fun.KindName} {fun.FullName}{ fun.FullParameterDisplayText }: {fun.FullReturnTypeDisplayText}",
        };

        public string MinimalDisplayText(Compilation atCompilation, SourceLocation atLocation) => symbol switch
        {
            MagicTypeSymbol => symbol.Name,
            
            ParameterSymbol parameter => $"parameter {parameter.Name}: {parameter.ParameterTypeMinimalDisplayText(atCompilation, atLocation)}",
            VariableSymbol { Kind: VariableKind.Var } variable => $"var {variable.Name}: {variable.Type.MinimalDisplayName(atCompilation, atLocation)}",
            VariableSymbol variable => $"let {variable.Name}: {variable.Type.MinimalDisplayName(atCompilation, atLocation)}",
            PatternVariableSymbol variable => $"let {variable.Name}: {variable.Type.MinimalDisplayName(atCompilation, atLocation)}",
            IterationVariableSymbol iterVar => $"let {iterVar.Name}: {iterVar.Type.MinimalDisplayName(atCompilation, atLocation)}",
            ConstSymbol constSymbol => $"const {constSymbol.MinimalDisplayName(atCompilation, atLocation)}: {constSymbol.Type.MinimalDisplayName(atCompilation, atLocation)}",
            FieldSymbol fieldSymbol => $"field {fieldSymbol.MinimalDisplayName(atCompilation, atLocation)}: {fieldSymbol.Type.MinimalDisplayName(atCompilation, atLocation)}",

            NamespaceSymbol or TypeSymbol or VariantSymbol 
                => $"{symbol.KindName} {symbol.MinimalDisplayName(atCompilation, atLocation)}",

            FunSymbol fun => $"{fun.KindName} {fun.MinimalDisplayName(atCompilation, atLocation)}{
                fun.MinimalParameterDisplayText(atCompilation, atLocation)}: {fun.MinimalReturnTypeDisplayText(atCompilation, atLocation)}",
        };
        
        public string MinimalDisplayName(Compilation atCompilation, SourceLocation atLocation)
        {
            if (symbol is ErrorTypeSymbol) return "???";
            if (symbol is TypeParameterSymbol or MagicTypeSymbol) return symbol.Name;
            if (symbol is RefTypeSymbol refType) return "&" + refType.Inner.MinimalDisplayName(atCompilation, atLocation);
            
            var symbolParts = symbol.SelfAndOwners()
                .Where(s => s.CanBeReferencedByName)
                .Reverse()
                .ToImmutableArray();

            var binder = new Binder(atCompilation, new BinderSideEffects());
            for (var partCount = 1; partCount <= symbolParts.Length; partCount++)
            {
                // Lookup each thing A.B.C
                var parts = symbolParts[^partCount..];
                var current = Lookup(parts[0].Name, null);
                for (var i = 1; i < parts.Length && current is not null; i++)
                    current = Lookup(parts[i].Name, current);

                if (current?.OriginalDefinition.FullName == symbol.OriginalDefinition.FullName)
                {
                    // Use those parts!
                    return string.Join('.', parts.Select(s => s switch
                    {
                        TypeSymbol { TypeParameters.Length: > 0 } type =>
                            $"{type.Name}[{string.Join(", ", type.TypeArguments.Select(t => t.MinimalDisplayName(atCompilation, atLocation)))}]",
                        FunSymbol { TypeParameters.Length: > 0 } fun =>
                            $"{fun.Name}[{string.Join(", ", fun.TypeArguments.Select(p => p.MinimalDisplayName(atCompilation, atLocation)))}]",
                        _ => s.Name
                    }));
                }
            }

            return symbol.FullName;

            Symbol? Lookup(string name, Symbol? parent)
            {
                var result = parent is null
                    ? binder.LookupName(name, atLocation, LookupOptions.Any)
                    : binder.LookupMembers(parent, name, LookupOptions.Any);
                if (result.SingleViable is not null)
                    return result.SingleViable;
                if (result.Viability is LookupViability.Viable && result.Symbols.All(s => s is FunSymbol))
                    return result.Symbols[0];
                return null;
            }
        }
    }

    extension(FunSymbol fun)
    {
        public string ShortDisplayTextWithParameterTypes => $"{fun.KindName} {fun.FullName}({
            string.Join(", ", fun.Parameters.Select(get_ParameterTypeFullDisplayText))})";

        private string FullParameterDisplayText
            => $"({string.Join(", ", fun.Parameters.Select(p => $"{p.Name}: {p.ParameterTypeFullDisplayText}"))})";
        private string MinimalParameterDisplayText(Compilation atCompilation, SourceLocation atLocation)
            => $"({string.Join(", ", fun.Parameters.Select(p => $"{p.Name}: {p.ParameterTypeMinimalDisplayText(atCompilation, atLocation)}"))})";

        private string FullReturnTypeDisplayText
            => (fun.IsReturnMut ? "mut " : "") + fun.ReturnType.FullName;
        private string MinimalReturnTypeDisplayText(Compilation atCompilation, SourceLocation atLocation)
            => (fun.IsReturnMut ? "mut " : "") + fun.ReturnType.MinimalDisplayName(atCompilation, atLocation);
    }

    extension(ImmutableArray<TypeSymbol> typeList)
    {
        private string FullTypeListDisplayText
            => typeList.Length > 0
                ? $"[{string.Join(", ", typeList.Select(p => $"{p.FullName}"))}]"
                : "";
    }

    extension(ParameterSymbol parameter)
    {
        private string ModeText => parameter.Mode switch
        {
            ParameterMode.Mut => "mut ",
            ParameterMode.Owned => "owned ",
            ParameterMode.Borrowed => "",
        };
        
        public string ParameterTypeFullDisplayText
            => $"{parameter.ModeText}{parameter.Type.FullName}";
        
        public string ParameterTypeMinimalDisplayText(Compilation atCompilation, SourceLocation atLocation)
            => $"{parameter.ModeText}{parameter.Type.MinimalDisplayName(atCompilation, atLocation)}";
    }
    extension(BoundArgument argument)
    {
        public string ArgumentTypeFullDisplayText
            => argument.IsMut ? $"mut {argument.Type.FullName}" : argument.Type.FullName;
    }
}