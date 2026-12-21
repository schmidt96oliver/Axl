using AxlCompiler.Text;

namespace AxlCompiler.Syntax;

public enum NumberLiteralSuffix
{
    None,
    I32,
    I64,
    F32,
    F64,
    U8,
}


public enum NumberLiteralBase
{
    Binary,
    Decimal,
    HexaDecimal,
}

public sealed class NumberLiteralToken(SourceRange range, NumberLiteralBase @base, string body, NumberLiteralSuffix suffix) 
    : Token(range, TokenKind.NumberLiteral, TokenKind.NumberLiteral, isMissing: body.Length == 0)
{
    public NumberLiteralBase Base { get; } = @base;

    /// <summary>
    /// Empty, if <see cref="Token.IsMissing"/> is <c>true</c>.
    /// Otherwise, the number with prefix, suffix and underscores removed.
    /// </summary>
    public string Body { get; } = body;

    public NumberLiteralSuffix Suffix { get; } = suffix;

    public bool HasDecimalPoint => Body.Contains('.');
}