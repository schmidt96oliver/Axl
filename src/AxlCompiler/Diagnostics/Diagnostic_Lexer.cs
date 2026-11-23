using System.Collections.Immutable;
using AxlCompiler.Syntax;
using AxlCompiler.Text;

namespace AxlCompiler.Diagnostics;

public partial record Diagnostic
{
    public sealed record UnknownNumberSuffix(SourceLocation Location) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [Location];

        public override string Message
            =>
                $"Only {string.Join(", ", SuffixNames[..^1])} or {SuffixNames[^1]} are valid number suffixes. Got '{Location.Text}'.";

        private static readonly ImmutableArray<string> SuffixNames
            = 
            [
                .. SyntaxFacts.NumberLiteralSuffixes.Keys
                    .Order()
                    .Select(n => $"'{n}'")
            ];
    }

    public sealed record UnknownEscapeSequence(SourceLocation Location) : Error
    {
        public override ImmutableArray<SourceLocation> Locations => [Location];
        public override string Message => $"Unknown escape sequence '{Location.Text}'.";
    }
}