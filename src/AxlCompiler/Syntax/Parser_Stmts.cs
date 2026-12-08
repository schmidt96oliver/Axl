using System.Diagnostics;

// ReSharper disable UnusedMethodReturnValue.Local

namespace AxlCompiler.Syntax;

public partial class Parser
{
    private MarkClose EnsureStmt(Anchor anchor)
    {
        if (_scanner.IsAt(FirstSet.Var))
            return EatVarDecl(anchor);

        if (_scanner.IsAt(TokenKind.WhileKw))
            return EatWhile(anchor);

        if (_scanner.IsAt(TokenKind.ForKw))
            return EatFor(anchor);
        
        return EnsureExprStmt(anchor);
    }
    
    private MarkClose EatStmt(Anchor anchor)
    {
        Debug.Assert(_scanner.IsAt(FirstSet.Stmt));
        return EnsureStmt(anchor);
    }

    private MarkClose EnsureExprStmt(Anchor anchor)
    {
        var stmt = _scanner.Open();

        var exprHasBody = _scanner.IsAt(TokenKind.IfKw) || _scanner.IsAt(TokenKind.SwitchKw) || _scanner.IsAt(TokenKind.OpenBrace);
            
        EnsureExpr(anchor | TokenKind.Semicolon);
            
        var semicolonOmissible = exprHasBody && _scanner.Last?.Kind is TokenKind.CloseBrace;
        if (semicolonOmissible && _scanner.IsAt(TokenKind.Semicolon))
            _scanner.EatKnown(TokenKind.Semicolon);
        else if (!semicolonOmissible)
            EnsureToken(TokenKind.Semicolon);
            
        return _scanner.Close(stmt, SyntaxKind.ExprStmt);
    }
    
    private MarkClose EatVarDecl(Anchor anchor)
    {
        Debug.Assert(_scanner.IsAt(FirstSet.Var));

        var varDecl = _scanner.Open();
        _scanner.Eat();

        EnsureToken(TokenKind.Identifier);

        // --- Optional type annotation
        if (_scanner.IsAt(TokenKind.Colon))
        {
            EnsureTypeAnnotation(anchor | TokenKind.Equal | TokenKind.Semicolon);
        }

        // --- Optional initializer
        if (_scanner.IsAt(TokenKind.Equal))
        {
            var initializer = _scanner.Open();
            _scanner.EatKnown(TokenKind.Equal);
            EnsureExpr(anchor | TokenKind.Semicolon);
            _scanner.Close(initializer, SyntaxKind.InitializerClause);
        }

        // --- Semicolon
        EnsureToken(TokenKind.Semicolon);

        return _scanner.Close(varDecl, SyntaxKind.VarDecl);
    }

    

    private MarkClose EatWhile(Anchor anchor)
    {
        Debug.Assert(_scanner.IsAt(TokenKind.WhileKw));

        var whileStmt = _scanner.Open();
        _scanner.EatKnown(TokenKind.WhileKw);

        EnsureParenthesizedExpr(anchor, SyntaxKind.ConditionClause);

        EnsureStmt(anchor);
        return _scanner.Close(whileStmt, SyntaxKind.WhileStmt);
    }
    private MarkClose EatFor(Anchor anchor)
    {
        Debug.Assert(_scanner.IsAt(TokenKind.ForKw));

        var forStmt = _scanner.Open();
        _scanner.EatKnown(TokenKind.ForKw);

        EnsureToken(TokenKind.OpenParen);
        EnsureToken(TokenKind.Identifier);
        EnsureToken(TokenKind.InKw);
        EnsureExpr(anchor | TokenKind.CloseParen | TokenKind.OpenBrace);
        EnsureToken(TokenKind.CloseParen);

        EnsureStmt(anchor);
        return _scanner.Close(forStmt, SyntaxKind.ForStmt);
    }
}