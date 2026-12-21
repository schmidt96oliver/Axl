using System.Diagnostics;
using AxlCompiler.Text;

namespace AxlCompiler.Syntax;

public class Token : SyntaxElement
{
    public TokenKind Kind { get; }

    /// <summary>
    /// The <see cref="TokenKind"/> this token has in specific contexts.
    /// </summary>
    public TokenKind ContextualKind { get; }

    public sealed override SourceRange FullRange { get; }
    public sealed override SourceRange? Range => SyntaxFacts.IsTrivia(Kind) ? null : FullRange;
    public bool IsMissing { get; }

    /// <summary>
    /// Some tokens carry a value and must be constructed as a derived type
    /// <see cref="NumberLiteralToken"/>, <see cref="StringTextToken"/>.
    /// </summary>
    protected Token(SourceRange range, TokenKind kind, TokenKind contextualKind, bool isMissing = false)
    {
        if (isMissing) Guard.MustBe(range.IsEmpty);

        Kind = kind;
        ContextualKind = contextualKind;
        FullRange = range;
        IsMissing = isMissing;
    }


    /// <summary>
    /// Returns this <see cref="Token"/> with a different <paramref name="kind"/>.
    /// <paramref name="kind"/> must not carry a value.
    /// </summary>
    public Token WithKind(TokenKind kind)
    {
        Guard.MustBe(!kind.HasValue);
        return new Token(FullRange, kind, ContextualKind);
    }
    
    
    /// <summary>
    /// Creates a token that carries no value.
    /// </summary>
    /// <exception cref="ArgumentException">If <paramref name="kind"/> carries a value. It must be constructed through special constructors.</exception>
    public static Token MakeSimple(SourceRange range, TokenKind kind, TokenKind? contextualKind = null)
    {
        Guard.MustBe(!kind.HasValue,
            "Construct through specialized static methods.");
        
        return new Token(range, kind, contextualKind ?? kind);
    }

    /// <summary>
    /// Creates a missing token of the specified <paramref name="kind"/>.
    /// <paramref name="kind"/> can carry a value. In this case, a token of
    /// the specific type with empty value is returned.
    /// </summary>
    public static Token MakeMissing(SourceRange range, TokenKind kind)
    {
        Guard.MustBe(range.IsEmpty);

        switch (kind)
        {
            case TokenKind.NumberLiteral:
                return new NumberLiteralToken(range, NumberLiteralBase.Decimal, body: string.Empty, NumberLiteralSuffix.None);
            case TokenKind.StringText:
                return new StringTextToken(range, processedText: string.Empty, isMissing: true);

            default:
                return new Token(range, kind, kind, isMissing: true);
        }
    }
    
    public static NumberLiteralToken MakeNumberLiteral(SourceRange range, NumberLiteralBase @base, string body, NumberLiteralSuffix suffix)
        => new(range, @base, body, suffix);

    public static StringTextToken MakeStringText(SourceRange range, string processedText)
        => new(range, processedText);
}