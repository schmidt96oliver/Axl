using System.Diagnostics;

namespace AxlCompiler.Syntax;

public partial class Parser
{
    /// <summary>
    /// Token sets taken from the ungrammar: FIRST sets of productions, plus the
    /// alternation groups it spells out inline.
    /// </summary>
    /// <remarks>
    /// Every kind in a FIRST set must be dispatched by the matching Eat method, which
    /// throws <see cref="UnreachableException"/> when the set is larger than its switch.
    /// Adding a construct therefore means editing both; a set that was forgotten fails
    /// silently here and is caught by the corpus, not by the parser.
    /// </remarks>
    private static class FirstSet
    {
        public static readonly TokenSet Expr = SyntaxFacts.PrefixOperators |
            TokenSet.Of(TokenKind.OpenParen,
            TokenKind.TrueKw, TokenKind.FalseKw,
            TokenKind.NumberLiteral,
            TokenKind.Identifier, TokenKind.MagicIdentifier,
            TokenKind.SelfKw,
            TokenKind.StringStart,
            TokenKind.Dot,
            TokenKind.IfKw, TokenKind.SwitchKw, TokenKind.OpenBrace,
            TokenKind.BreakKw, TokenKind.ContinueKw, TokenKind.ReturnKw
        );

        public static readonly TokenSet Pattern = TokenSet.Of(TokenKind.Identifier, TokenKind.Dot, TokenKind.LetKw);

        public static readonly TokenSet Var = TokenSet.Of(TokenKind.VarKw, TokenKind.LetKw);

        public static readonly TokenSet NonExprStmt = Var | TokenKind.WhileKw | TokenKind.ForKw;

        public static readonly TokenSet Stmt = Expr | NonExprStmt;


        public static readonly TokenSet StringPart = TokenSet.Of(
            TokenKind.StringStart, TokenKind.StringText, TokenKind.StringEnd);


        public static readonly TokenSet StringContinuation = TokenSet.Of(
            TokenKind.StringText, TokenKind.StringEnd, TokenKind.OpenBrace);

        public static readonly TokenSet EnumDecl = TokenSet.Of(TokenKind.EnumKw);
        
        public static readonly TokenSet FieldDecl = TokenSet.Of(TokenKind.Identifier);

        public static readonly TokenSet StructOrClassDecl = TokenSet.Of(TokenKind.StructKw, TokenKind.ClassKw, TokenKind.RefOnlyKw);

        public static readonly TokenSet FunDecl = TokenSet.Of(TokenKind.StaticKw, TokenKind.MutKw, TokenKind.FunKw);

        public static readonly TokenSet FunDeclRecovery = TokenSet.Of(TokenKind.StaticKw, TokenKind.FunKw);

        public static readonly TokenSet FunName = SyntaxFacts.DeclarableOperators | TokenKind.Identifier;

        public static readonly TokenSet ConstDecl = TokenSet.Of(TokenKind.ConstKw);
        public static readonly TokenSet InitDecl = TokenSet.Of(TokenKind.InitKw, TokenKind.UnderscoreInitKw);
    }
}