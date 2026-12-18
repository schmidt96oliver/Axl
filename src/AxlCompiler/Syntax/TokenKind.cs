namespace AxlCompiler.Syntax;

public enum TokenKind
{
    Identifier,
    
    /// <summary>
    /// `@` followed by an identifier. Text will include `@`
    /// </summary>
    MagicIdentifier,
    
    Comment,
    Whitespace,
    UnknownCharacters,
    Eof,

    /// <summary>
    /// A token inserted for retrieving possible continuations at a given point.
    /// </summary>
    ContinuationProbe,

    // --- Keywords
    FunKw,
    VarKw,
    LetKw,
    NamespaceKw,
    ReturnKw,
    IfKw,
    ElseKw,
    WhileKw,
    BreakKw,
    ContinueKw,
    UsingKw,
    StructKw,
    StaticKw,
    SelfKw,
    MutKw,
    ConstKw,
    ClassKw,
    ForKw,
    InKw,
    InitKw,
    UnderscoreInitKw,
    DivKw,
    ModKw,
    EnumKw,
    IsKw,
    SwitchKw,
    RefOnlyKw,

    // --- Literals
    NumberLiteral,
    StringStart,
    StringText,
    StringEnd,
    TrueKw,
    FalseKw,

    // --- Symbols
    Dot,
    Comma,
    Semicolon,
    Colon,
    Ampersand,
    DoubleAmpersand,
    DoubleVerticalBar,
    Bang,
    DoubleDot,
    DoubleRightArrow,

    // --- Assignment Symbols
    Equal,
    PlusEqual,
    MinusEqual,
    StarEqual,
    SlashEqual,

    // --- Bracket Symbols
    OpenParen,
    CloseParen,
    OpenBrace,
    CloseBrace,
    OpenBracket,
    CloseBracket,

    // --- Mathematical Symbols
    Plus,
    Minus,
    Star,
    Slash,
    DoubleEqual,
    BangEqual,
    LessThan,
    LessThanEqual,
    GreaterThan,
    GreaterThanEqual,
}

public static class TokenKindExtensions
{
    extension(TokenKind kind)
    {
        public bool IsTrivia => SyntaxFacts.IsTrivia(kind);

        public bool HasValue => kind is TokenKind.NumberLiteral or TokenKind.StringText;
    }
}