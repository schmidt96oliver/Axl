using System.Collections.Frozen;
using System.Diagnostics;

namespace AxlCompiler.Syntax;

public static class SyntaxFacts
{
    public static readonly FrozenDictionary<string, NumberLiteralSuffix> NumberLiteralSuffixes =
        new Dictionary<string, NumberLiteralSuffix>
        {
            ["u8"] = NumberLiteralSuffix.U8,
            ["i32"] = NumberLiteralSuffix.I32,
            ["i64"] = NumberLiteralSuffix.I64,
            ["f32"] = NumberLiteralSuffix.F32,
            ["f64"] = NumberLiteralSuffix.F64,
        }.ToFrozenDictionary();

    public static string? GetText(TokenKind kind) => kind switch
    {
        // --- Keywords
        TokenKind.FunKw => "fun",
        TokenKind.VarKw => "var",
        TokenKind.NamespaceKw => "namespace",
        TokenKind.ReturnKw => "return",
        TokenKind.IfKw => "if",
        TokenKind.ElseKw => "else",
        TokenKind.WhileKw => "while",
        TokenKind.BreakKw => "break",
        TokenKind.ContinueKw => "continue",
        TokenKind.UsingKw => "using",
        TokenKind.LetKw => "let",
        TokenKind.StructKw => "struct",
        TokenKind.StaticKw => "static",
        TokenKind.SelfKw => "self",
        TokenKind.MutKw => "mut",
        TokenKind.ConstKw => "const",
        TokenKind.ForKw => "for",
        TokenKind.InKw => "in",
        TokenKind.InitKw => "init",
        TokenKind.UnderscoreInitKw => "_init",
        TokenKind.DivKw => "div",
        TokenKind.ModKw => "mod",
        TokenKind.EnumKw => "enum",
        TokenKind.IsKw => "is",
        TokenKind.SwitchKw => "switch",
        TokenKind.NoCopyKw => "nocopy",
        TokenKind.CopyKw => "copy",

        // --- Literals
        TokenKind.StringStart => "\"",
        TokenKind.StringEnd => "\"",
        TokenKind.TrueKw => "true",
        TokenKind.FalseKw => "false",

        // --- Symbols
        TokenKind.Dot => ".",
        TokenKind.DoubleDot => "..",
        TokenKind.Comma => ",",
        TokenKind.Semicolon => ";",
        TokenKind.Colon => ":",
        TokenKind.Ampersand => "&",
        TokenKind.DoubleAmpersand => "&&",
        TokenKind.DoubleVerticalBar => "||",
        TokenKind.Bang => "!",
        TokenKind.DoubleRightArrow => "=>",

        // --- Assignment Symbols
        TokenKind.Equal => "=",
        TokenKind.PlusEqual => "+=",
        TokenKind.MinusEqual => "-=",
        TokenKind.StarEqual => "*=",
        TokenKind.SlashEqual => "/=",

        // --- Bracket Symbols
        TokenKind.OpenParen => "(",
        TokenKind.CloseParen => ")",
        TokenKind.OpenBrace => "{",
        TokenKind.CloseBrace => "}",
        TokenKind.OpenBracket => "[",
        TokenKind.CloseBracket => "]",

        // --- Mathematical Symbols
        TokenKind.Plus => "+",
        TokenKind.Minus => "-",
        TokenKind.Star => "*",
        TokenKind.Slash => "/",
        TokenKind.DoubleEqual => "==",
        TokenKind.BangEqual => "!=",
        TokenKind.LessThan => "<",
        TokenKind.LessThanEqual => "<=",
        TokenKind.GreaterThan => ">",
        TokenKind.GreaterThanEqual => ">=",

        TokenKind.Identifier or TokenKind.MagicIdentifier or
            TokenKind.Comment or
            TokenKind.Whitespace or
            TokenKind.UnknownCharacters or
            TokenKind.Eof or
            TokenKind.ContinuationProbe or
            TokenKind.NumberLiteral or
            TokenKind.StringText
            => null,
    };

    public static TokenKind? GetKeywordKind(ReadOnlySpan<char> text)
    {
        // Short-circuit
        // Shortest keyword is 2 chars (if)
        // Longest keyword is 8 chars (continue)
        if (text.Length is < 2 or > 9)
            return null;

        // --- Keyword?
        return text switch
        {
            "break" => TokenKind.BreakKw,
            "continue" => TokenKind.ContinueKw,
            "else" => TokenKind.ElseKw,
            "fun" => TokenKind.FunKw,
            "false" => TokenKind.FalseKw,
            "if" => TokenKind.IfKw,
            "while" => TokenKind.WhileKw,
            "namespace" => TokenKind.NamespaceKw,
            "return" => TokenKind.ReturnKw,
            "true" => TokenKind.TrueKw,
            "using" => TokenKind.UsingKw,
            "var" => TokenKind.VarKw,
            "let" => TokenKind.LetKw,
            "struct" => TokenKind.StructKw,
            "nocopy" => TokenKind.NoCopyKw,
            "static" => TokenKind.StaticKw,
            "self" => TokenKind.SelfKw,
            "mut" => TokenKind.MutKw,
            "const" => TokenKind.ConstKw,
            "for" => TokenKind.ForKw,
            "in" => TokenKind.InKw,
            "init" => TokenKind.InitKw,
            "_init" => TokenKind.UnderscoreInitKw,
            "div" => TokenKind.DivKw,
            "mod" => TokenKind.ModKw,
            "enum" => TokenKind.EnumKw,
            "is" => TokenKind.IsKw,
            "switch" => TokenKind.SwitchKw,
            
            _ => null,
        };
    }

    public static TokenKind? GetContextualKeywordKind(ReadOnlySpan<char> text)
    {
        return text switch
        {
            "copy" => TokenKind.CopyKw,

            _ => GetKeywordKind(text),
        };
    }

    public static bool IsKeyword(TokenKind kind)
        => GetText(kind) is { } text && GetContextualKeywordKind(text) is not null;

    public static bool IsWord(TokenKind kind)
        => kind is TokenKind.Identifier or TokenKind.MagicIdentifier || IsKeyword(kind);

    public static bool IsTrivia(TokenKind kind)
        => kind is TokenKind.Whitespace or TokenKind.Comment;

    public static bool IsBinaryOperator(TokenKind kind)
        => TryGetInfixPrecedence(kind) is not null;

    public static bool IsUnaryOperator(TokenKind kind)
        => TryGetPrefixPrecedence(kind) is not null;

    public static bool IsComparisonOperator(TokenKind kind)
        => kind is TokenKind.DoubleEqual or TokenKind.BangEqual or TokenKind.LessThan or TokenKind.LessThanEqual
            or TokenKind.GreaterThan or TokenKind.GreaterThanEqual;

    /// <summary>
    /// Whether <paramref name="kind"/> describes an operator that can be declared
    /// in source text.
    /// </summary>
    public static bool IsDeclarableOperator(TokenKind kind)
        => DeclarableOperators.Contains(kind);

    public static bool IsIdentifier(ReadOnlySpan<char> name)
    {
        if (name.Length == 0) return false;
        if (!char.IsAsciiLetter(name[0]) && name[0] is not '_') return false;
        
        foreach (var c in name)
            if (!char.IsAsciiLetterOrDigit(c) && c is not '_')
                return false;

        return true;
    }

    public static bool IsIdentifierOrMagicIdentifier(ReadOnlySpan<char> name)
        => IsIdentifier(name) || name.Length > 0 && name[0] is '@' && IsIdentifier(name[1..]);

    public static readonly TokenSet PrefixOperators = TokenSet.Of(TokenKind.Minus, TokenKind.Bang, TokenKind.Ampersand);

    public static readonly TokenSet InfixOperators = TokenSet.Of(
        TokenKind.Star, TokenKind.Slash, TokenKind.Plus, TokenKind.Minus, TokenKind.DivKw, TokenKind.ModKw,
        TokenKind.LessThan, TokenKind.LessThanEqual, TokenKind.GreaterThan, TokenKind.GreaterThanEqual,
        TokenKind.DoubleEqual, TokenKind.BangEqual,
        TokenKind.DoubleAmpersand, TokenKind.DoubleVerticalBar,
        TokenKind.Equal, TokenKind.PlusEqual, TokenKind.MinusEqual, TokenKind.StarEqual, TokenKind.SlashEqual,
        TokenKind.DoubleDot);

    public static readonly TokenSet PostfixOperators =
        TokenSet.Of(TokenKind.Dot, TokenKind.OpenParen, TokenKind.OpenBracket, TokenKind.IsKw);

    /// <summary>
    /// All operators that can be declared in source text.
    /// </summary>
    public static readonly TokenSet DeclarableOperators = TokenSet.Of(
        TokenKind.Plus, TokenKind.Minus, TokenKind.Star, TokenKind.Slash, TokenKind.Bang,
        TokenKind.DivKw, TokenKind.ModKw, 
        TokenKind.LessThan, TokenKind.LessThanEqual, TokenKind.GreaterThan, TokenKind.GreaterThanEqual,
        TokenKind.DoubleEqual, TokenKind.BangEqual);

    public static Precedence? TryGetPrefixPrecedence(TokenKind kind)
    {
        if (!PrefixOperators.Contains(kind)) return null;

        return kind switch
        {
            TokenKind.Minus => Precedence.Negate,
            TokenKind.Bang => Precedence.LogicNot,
            TokenKind.Ampersand => Precedence.Reference,
            _ => throw new UnreachableException(),
        };
    }

    public static Precedence GetPrefixPrecedence(TokenKind kind)
    {
        Guard.MustBe(PrefixOperators.Contains(kind));
        return TryGetPrefixPrecedence(kind)!.Value;
    }

    public static Precedence? TryGetInfixPrecedence(TokenKind kind)
    {
        if (!InfixOperators.Contains(kind)) return null;

        return kind switch
        {
            TokenKind.Star or TokenKind.Slash or TokenKind.DivKw or TokenKind.ModKw => Precedence.Factor,
            TokenKind.Plus or TokenKind.Minus => Precedence.Sum,

            TokenKind.LessThan or TokenKind.LessThanEqual or TokenKind.GreaterThan or TokenKind.GreaterThanEqual
                or TokenKind.DoubleEqual or TokenKind.BangEqual => Precedence.Comparison,

            TokenKind.DoubleDot => Precedence.Range,

            TokenKind.DoubleAmpersand => Precedence.LogicAnd,
            TokenKind.DoubleVerticalBar => Precedence.LogicOr,

            TokenKind.Equal or TokenKind.PlusEqual or TokenKind.StarEqual or
                TokenKind.MinusEqual or TokenKind.SlashEqual => Precedence.Assign,

            _ => throw new UnreachableException(),
        };
    }

    public static Precedence GetInfixPrecedence(TokenKind kind)
    {
        Guard.MustBe(InfixOperators.Contains(kind));
        return TryGetInfixPrecedence(kind)!.Value;
    }

    public static Precedence? TryGetPostfixPrecedence(TokenKind kind)
    {
        if (!PostfixOperators.Contains(kind)) return null;

        return kind switch
        {
            TokenKind.Dot => Precedence.Dot,
            TokenKind.OpenParen => Precedence.ArgList,
            TokenKind.OpenBracket => Precedence.ArgList,
            TokenKind.IsKw => Precedence.IsPattern,
            _ => throw new UnreachableException(),
        };
    }

    public static Precedence GetPostfixPrecedence(TokenKind kind)
    {
        Guard.MustBe(PostfixOperators.Contains(kind));
        return TryGetPostfixPrecedence(kind)!.Value;
    }
}