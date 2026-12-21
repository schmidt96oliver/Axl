
# Top-Level

NamespaceFile    = NamespaceDecl UsingDirective* MemberDecl*
ScriptFile       = UsingDirective* Stmt*

NamespaceDecl      = "namespace" NamespaceName ";"
UsingDirective     = "using" TypeName ";"

NamespaceName      = Identifier ("." Identifier)*

## Member Declarations
MemberDecl       = ConstDecl | FnDecl | StructDecl | EnumDecl
                
FunDecl          = Annotation* "static"? "mut"? "fun" FunName TypeParamList? ParamList ReturnTypeAnnotation? FunBody
FunName          = Identifier | "+" | "-" | "*" | "/" | "<" | "<=" | ">" | ">=" |"==" | "!=" | "!"
FunBody          = "=>" "mut"? Expr ";"
                | BlockExpr
                | ";"
ReturnTypeAnnotation = ":" "mut"? TypeName

TypeParamList   = "[" TypeParam ("," TypeParam)* "]"****
TypeParam       = IdName TypeParamRestriction?
TypeParamRestriction = ":" "copy"

ParamList       = "(" ")"
                | "(" Param ("," Param)* ")"
Param           = "mut"? IdName TypeAnnotation?

EnumDecl        = Annotation* "enum" IdName TypeParamList? EnumBody
EnumBody        = "{" (ConstDecl | FunDecl | VariantDecl)* "}"
VariantDecl     = IdName VariantPayload? ";"
VariantPayload  = "(" TypeName ")"

Struct          = "refonly"? "struct" IdName TypeParamList? (StructBody | ";")
StructBody      = "{" (ConstDecl | FieldDecl | FunDecl | InitDecl)* "}"
FieldDecl       = IdName TypeAnnotation ";"

InitDecl        = ("init" | "_init") (";" | ParamList BlockExpr)

Annotation      = "@" IdName

ConstDecl       = "const" IdName TypeAnnotation "=" Expr ";"

## Statements
Stmt        = ExprStmt
            | VarDecl
            | WhileStmt
            | ForStmt

ExprStmt    = Expr ";"

VarDecl             = ("var" | "let") IdName TypeAnnotation? InitializerClause? ";"
InitializerClause   = "=" Expr

WhileStmt   = "while" "(" Expr ")" Block
ForStmt     = "for" "(" Identifer "in" Expr ")" Block



# Expressions
Expr        = BlockExpr
            | IfExpr
            | Break | Continue | Return
            | Literal | IdName | StringExpr
            | Group | Binary | Unary
            | Call
            | MemberAccess | Deref
            | AssignExpr
            | IsPatternExpr
            | SwitchExpr

IsPatternExpr   = Expr "is" Pattern

BlockExpr   = "{" Stmt* "}"

IfExpr      = "if" (Expr) Expr (";"? "else" Expr)
SwitchExpr  = "switch" "(" Expr ")" ("{" SwitchArm ("," SwitchArm)* ","? "}" | "{" "}")
SwitchArm   = (Pattern | "else") "=>" Expr

AssignExpr  = Expr ("="|"+="|"-=") Expr

Group       = "(" Expr ")"

Literal     = "true" | "false"
            | NumberLiteral

Binary      = Expr ("+"|"-"|"*"|"/"|"<"|"<="|">"|">="  |"=="|"!=" |"&&"|"||") Expr
Unary       = ("-" | "!" | "&") Expr

MemberAccess= Expr "." IdName
            | "." IdName
Deref       = "." "*"
Call        = Expr ArgList

ArgList     = "(" ")"
            | "(" Arg ("," Arg)* ")"
Arg         = (IdName "=") "mut"? Expr

StringExpr            = StringStart (StringText | StringInterpolation)* StringEnd
StringInterpolation   = "{" Expr? "}"
> Can be empty to allow multi-line breaks.

Break       = "break"
Continue    = "continue"
Return      = "return" ("mut"? Expr)?

## Patterns

Pattern     = NamePattern | LetPattern

NamePattern = TypeName ("(" Pattern ")")?
LetPattern  = "let" Identifier

## Type Names
TypeName        = IdName 
                | (TypeName ("." IdName))
                | IdName "[" TypeName ("," TypeName)* "]"
                | "." IdName
                | "&" TypeName
> Deliberately a subset of Expr. And the parser produces the corresponding Expr.

TypeAnnotation  = ":" TypeName

# Precedence Table
. (                 (left-assoc)
-                   (prefix)
* /                 (left-assoc)
+ -                 (left-assoc)
< <= > >= == !=     (ambig assoc)
not                 (prefix)
and                 (left-assoc, ambig with or)
or                  (left-assoc, ambig with and)
=                   (right-assoc)