using System.Diagnostics;
using AxlCompiler.Diagnostics;

// ReSharper disable UnusedMethodReturnValue.Local
// ReSharper disable ClassCannotBeInstantiated

namespace AxlCompiler.Syntax;

public partial class Parser
{

    private bool IsAtMember(params ReadOnlySpan<SyntaxKind> allowedDeclarations)
    {
        var isAt = false;
        isAt |= allowedDeclarations.Contains(SyntaxKind.FunDecl) && _scanner.IsAt(FirstSet.FunDecl);
        isAt |= allowedDeclarations.Contains(SyntaxKind.StructDecl) && _scanner.IsAt(FirstSet.StructDecl);
        isAt |= allowedDeclarations.Contains(SyntaxKind.FieldDecl) && _scanner.IsAt(FirstSet.FieldDecl);
        isAt |= allowedDeclarations.Contains(SyntaxKind.ConstDecl) && _scanner.IsAt(FirstSet.ConstDecl);
        isAt |= allowedDeclarations.Contains(SyntaxKind.EnumDecl) && _scanner.IsAt(FirstSet.EnumDecl);
        return isAt;
    }
    
    private MarkClose EatMember(Anchor anchor, params ReadOnlySpan<SyntaxKind> allowedDeclarations)
    {
        Debug.Assert(IsAtMember(allowedDeclarations));

        if (_scanner.IsAt(FirstSet.FunDecl) && allowedDeclarations.Contains(SyntaxKind.FunDecl))
            return EatFunDecl(anchor);
        if (_scanner.IsAt(FirstSet.StructDecl) && allowedDeclarations.Contains(SyntaxKind.StructDecl))
            return EatStructDecl(anchor);
        if (_scanner.IsAt(FirstSet.FieldDecl) && allowedDeclarations.Contains(SyntaxKind.FieldDecl))
            return EatFieldDecl(anchor);
        if (_scanner.IsAt(FirstSet.ConstDecl) && allowedDeclarations.Contains(SyntaxKind.ConstDecl))
            return EatConstDecl(anchor);
        if (_scanner.IsAt(FirstSet.EnumDecl) && allowedDeclarations.Contains(SyntaxKind.EnumDecl))
            return EatEnumDecl(anchor);

        throw new UnreachableException();
    }


    private MarkClose EatEnumDecl(Anchor anchor)
    {
        var decl = _scanner.Open();
        _scanner.EatKnown(TokenKind.EnumKw);

        EnsureToken(TokenKind.Identifier);

        if (_scanner.IsAt(TokenKind.OpenBracket))
            EatTypeParamList(anchor);

        if (_scanner.IsAt(TokenKind.Semicolon))
            _scanner.Eat();
        else
            EnsureEnumBody(anchor);

        return _scanner.Close(decl, SyntaxKind.EnumDecl);
    }

    private MarkClose EnsureEnumBody(Anchor anchor)
    {
        var body = _scanner.Open();
        EnsureToken(TokenKind.OpenBrace);

        var bodyAnchor = anchor | TokenKind.CloseBrace | TokenKind.Semicolon | FirstSet.FunDeclRecovery
                         | FirstSet.ConstDecl;

        foreach (var _ in _scanner.MustEatEachIteration())
        {
            if (IsAtMember(SyntaxKind.FunDecl, SyntaxKind.ConstDecl))
                EatMember(bodyAnchor, SyntaxKind.FunDecl, SyntaxKind.ConstDecl);

            else if (_scanner.IsAt(TokenKind.Identifier))
                EatVariantDecl(bodyAnchor);

            // --- lone ";" special case
            else if (_scanner.IsAt(TokenKind.Semicolon, isGrammarCheck: false))
                _scanner.EatIntoGarbageAndReport(ExpectedSyntax.Stmt);

            // --- Closing tokens
            else if (_scanner.IsAt(TokenKind.CloseBrace))
                break;
            else if (_scanner.IsAt(anchor, isGrammarCheck: false))
                break;

            // --- Garbage
            else
            {
                var recovered = RecoverToAndReport(bodyAnchor | TokenKind.Identifier, ExpectedSyntax.Member);

                // If it's followed by a ';', eat it into an error silently.
                if (recovered && _scanner.IsAt(TokenKind.Semicolon, isGrammarCheck: false))
                    _scanner.EatInto(SyntaxKind.Garbage);
            }
        }

        EnsureToken(TokenKind.CloseBrace);
        return _scanner.Close(body, SyntaxKind.EnumBody);
    }

    private MarkClose EatVariantDecl(Anchor anchor)
    {
        var variant = _scanner.Open();

        _scanner.EatKnown(TokenKind.Identifier);

        if (_scanner.IsAt(TokenKind.OpenParen))
            EatVariantPayload(anchor | TokenKind.Semicolon);
        
        EnsureToken(TokenKind.Semicolon);

        return _scanner.Close(variant, SyntaxKind.VariantDecl);
    }

    private MarkClose EatVariantPayload(Anchor anchor)
    {
        var payload = _scanner.Open();
        _scanner.EatKnown(TokenKind.OpenParen);
        EnsureTypeName(anchor);
        EnsureToken(TokenKind.CloseParen);
        return _scanner.Close(payload, SyntaxKind.VariantPayload);
    }

    private MarkClose EatStructDecl(Anchor anchor)
    {
        Debug.Assert(_scanner.IsAt(TokenKind.StructKw) || _scanner.IsAt(TokenKind.NoCopyKw));

        var decl = _scanner.Open();

        if (_scanner.IsAt(TokenKind.NoCopyKw))
        {
            _scanner.Eat();
            if (!_scanner.IsAt(TokenKind.StructKw))
            {
                _scanner.ReportMissingTokenHere(TokenKind.StructKw);
                return _scanner.Close(decl, SyntaxKind.Garbage);
            }
        }
        
        _scanner.EatKnown(TokenKind.StructKw);

        EnsureToken(TokenKind.Identifier);

        if (_scanner.IsAt(TokenKind.OpenBracket))
            EatTypeParamList(anchor);

        if (_scanner.IsAt(TokenKind.Semicolon))
            _scanner.Eat();
        else
            EnsureStructBody(anchor);

        return _scanner.Close(decl, SyntaxKind.StructDecl);
    }

    private MarkClose EnsureStructBody(Anchor anchor)
    {
        var body = _scanner.Open();
        EnsureToken(TokenKind.OpenBrace);

        var bodyAnchor = anchor | FirstSet.InitDecl | TokenKind.CloseBrace | TokenKind.Semicolon;

        foreach (var _ in _scanner.MustEatEachIteration())
        {
            if (IsAtMember(SyntaxKind.FunDecl, SyntaxKind.FieldDecl, SyntaxKind.ConstDecl))
                EatMember(bodyAnchor, SyntaxKind.FunDecl, SyntaxKind.FieldDecl, SyntaxKind.ConstDecl);

            else if (_scanner.IsAt(FirstSet.InitDecl))
                EatInitDecl(bodyAnchor);

            // --- lone ";" special case
            else if (_scanner.IsAt(TokenKind.Semicolon, isGrammarCheck: false))
                _scanner.EatIntoGarbageAndReport(ExpectedSyntax.Stmt);

            // --- Closing tokens
            else if (_scanner.IsAt(TokenKind.CloseBrace))
                break;
            else if (_scanner.IsAt(anchor, isGrammarCheck: false))
                break;

            // --- Garbage
            else
            {
                var recovered = RecoverToAndReport(bodyAnchor | FirstSet.FieldDecl, ExpectedSyntax.Member);

                // If it's followed by a ';', eat it into an error silently.
                if (recovered && _scanner.IsAt(TokenKind.Semicolon, isGrammarCheck: false))
                    _scanner.EatInto(SyntaxKind.Garbage);
            }
        }

        EnsureToken(TokenKind.CloseBrace);
        return _scanner.Close(body, SyntaxKind.StructBody);
    }

    private MarkClose EatInitDecl(Anchor anchor)
    {
        Debug.Assert(_scanner.IsAt(FirstSet.InitDecl));

        var initDecl = _scanner.Open();

        _scanner.Eat();

        if (_scanner.IsAt(TokenKind.Semicolon))
        {
            _scanner.Eat();
            return _scanner.Close(initDecl, SyntaxKind.InitDecl);
        }

        EnsureParamList(anchor);
        EnsureBlock(anchor);
        return _scanner.Close(initDecl, SyntaxKind.InitDecl);
    }

    private MarkClose EatConstDecl(Anchor anchor)
    {
        Debug.Assert(_scanner.IsAt(FirstSet.ConstDecl));

        var decl = _scanner.Open();
        
        _scanner.EatKnown(TokenKind.ConstKw);
        EnsureToken(TokenKind.Identifier);
        EnsureTypeAnnotation(anchor | TokenKind.Semicolon);
        EnsureToken(TokenKind.Equal);
        EnsureExpr(anchor | TokenKind.Semicolon);
        EnsureToken(TokenKind.Semicolon);

        return _scanner.Close(decl, SyntaxKind.ConstDecl);
    }

    private MarkClose EatFieldDecl(Anchor anchor)
    {
        Debug.Assert(_scanner.IsAt(FirstSet.FieldDecl));

        var decl = _scanner.Open();
        _scanner.EatKnown(TokenKind.Identifier);
        
        EnsureTypeAnnotation(anchor | TokenKind.Semicolon);
        EnsureToken(TokenKind.Semicolon);
        return _scanner.Close(decl, SyntaxKind.FieldDecl);
    }

    private MarkClose EnsureNamespaceName()
    {
        var namespaceName = _scanner.Open();
        EnsureToken(TokenKind.Identifier, ExpectedSyntax.NamespaceName);

        foreach (var _ in _scanner.MustEatEachIteration())
            if (_scanner.IsAt(TokenKind.Dot))
            {
                _scanner.Eat();
                EnsureToken(TokenKind.Identifier);
            }
            else
                break;

        return _scanner.Close(namespaceName, SyntaxKind.NamespaceName);
    }

    private MarkClose EatNamespaceDecl()
    {
        Debug.Assert(_scanner.IsAt(TokenKind.NamespaceKw));

        var namespaceDecl = _scanner.Open();

        _scanner.EatKnown(TokenKind.NamespaceKw);
        EnsureNamespaceName();
        EnsureToken(TokenKind.Semicolon);

        return _scanner.Close(namespaceDecl, SyntaxKind.NamespaceDecl);
    }

    private MarkClose EatFunDecl(Anchor anchor)
    {
        Debug.Assert(_scanner.IsAt(FirstSet.FunDecl));

        var decl = _scanner.Open();
        
        _scanner.EatIfPresent(TokenKind.StaticKw);
        _scanner.EatIfPresent(TokenKind.MutKw);

        if (!_scanner.IsAt(TokenKind.FunKw))
        {
            _scanner.ReportMissingTokenHere(TokenKind.FunKw);
            return _scanner.Close(decl, SyntaxKind.Garbage);
        }

        _scanner.EatKnown(TokenKind.FunKw);
        EnsureFunName();

        if (_scanner.IsAt(TokenKind.OpenBracket))
            EatTypeParamList(anchor);

        EnsureParamList(anchor | TokenKind.OpenBrace | TokenKind.Colon |
                        TokenKind.Semicolon | TokenKind.Equal);

        if (_scanner.IsAt(TokenKind.Colon))
            EatReturnTypeAnnotation(anchor);

        EnsureFunBody(anchor);

        return _scanner.Close(decl, SyntaxKind.FunDecl);
    }

    private MarkClose EatReturnTypeAnnotation(Anchor anchor)
    {
        var annotation = _scanner.Open();
        _scanner.EatKnown(TokenKind.Colon);
        _scanner.EatIfPresent(TokenKind.MutKw);
        EnsureTypeName(anchor);
        return _scanner.Close(annotation, SyntaxKind.ReturnTypeAnnotation);
    }

    private MarkClose EnsureFunName()
    {
        var funName = _scanner.Open();
        if (_scanner.IsAt(FirstSet.FunName))
            _scanner.Eat();
        else
            EnsureToken(TokenKind.Identifier, ExpectedSyntax.FunName);
        return _scanner.Close(funName, SyntaxKind.FunName);
    }

    private MarkClose EatTypeParamList(Anchor anchor)
    {
        var itemFirst = TokenSet.Of(TokenKind.Identifier);

        return EnsureDelimitedList(anchor,
            openToken: TokenKind.OpenBracket,
            closeToken: TokenKind.CloseBracket,
            listKind: SyntaxKind.TypeParamList,
            itemFirst,
            allowEmpty: false,
            ensureItem: EnsureTypeParam,
            expectedOpenSyntax: TokenKind.OpenBracket,
            expectedItemSyntax: ExpectedSyntax.TypeParamName);

        MarkClose EnsureTypeParam(Anchor _)
        {
            var typeParam = _scanner.Open();
            EnsureToken(TokenKind.Identifier, ExpectedSyntax.TypeParamName);

            if (_scanner.IsAt(TokenKind.Colon))
                EatTypeParamRestriction();
            
            return _scanner.Close(typeParam, SyntaxKind.TypeParam);
        }
    }

    private MarkClose EatTypeParamRestriction()
    {
        var restriction = _scanner.Open();
        _scanner.EatKnown(TokenKind.Colon);
        EnsureContextualToken(TokenKind.CopyKw);
        return _scanner.Close(restriction, SyntaxKind.TypeParamCopyRestriction);
    }

    private MarkClose EnsureFunBody(Anchor anchor)
    {
        var fnBody = _scanner.Open();

        if (_scanner.IsAt(TokenKind.Equal))
        {
            _scanner.EatKnown(TokenKind.Equal);

            _scanner.EatIfPresent(TokenKind.MutKw);
            EnsureExpr(anchor);
            EnsureToken(TokenKind.Semicolon);
        }
        else if (_scanner.IsAt(TokenKind.Semicolon))
            _scanner.EatKnown(TokenKind.Semicolon);
        else
        {
            EnsureBlock(anchor, ExpectedSyntax.FunBody);

            // Allow a semicolon if it's there for resilience.
            if (_scanner.IsAt(TokenKind.Semicolon))
                _scanner.Eat();
        }

        return _scanner.Close(fnBody, SyntaxKind.FunBody);
    }

    private MarkClose EnsureParamList(Anchor anchor)
    {
        // Add ':' and type names to the first set, to catch
        // cases like 'fun A( : i32)' gracefully.
        var itemFirst = TokenSet.Of(TokenKind.MutKw, TokenKind.Identifier, TokenKind.Colon);

        return EnsureDelimitedList(anchor,
            openToken: TokenKind.OpenParen,
            closeToken: TokenKind.CloseParen,
            listKind: SyntaxKind.ParamList,
            itemFirst,
            allowEmpty: true,
            ensureItem: EnsureParam,
            expectedOpenSyntax: ExpectedSyntax.ParamList,
            expectedItemSyntax: ExpectedSyntax.Param);

        MarkClose EnsureParam(Anchor paramAnchor)
        {
            var param = _scanner.Open();

            _scanner.EatIfPresent(TokenKind.MutKw);
            EnsureToken(TokenKind.Identifier,
                expectedSyntax: _scanner.IsAt(itemFirst, isGrammarCheck: false)
                    ? TokenKind.Identifier
                    : ExpectedSyntax.Param);

            EnsureTypeAnnotation(paramAnchor);
            return _scanner.Close(param, SyntaxKind.Param);
        }
    }
}