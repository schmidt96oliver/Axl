namespace AxlCompiler.Syntax;

public enum SyntaxKind
{
    /// <summary>
    /// Flat tokens the parser could not understand. They have
    /// no relevance for consumers.
    /// </summary>
    Garbage,

    /// <summary>
    /// An expr the parser could understand, but only
    /// ambiguously. Only used by invalidly chained operators
    /// now. Can be consumed with caution.
    /// </summary>
    ErrorExpr,

    // Top-Level
    File,
    UsingDirective,

    // Statements
    ExprStmt,
    VarDecl,
    WhileStmt,
    ForStmt,


    // Declarations
    NamespaceDecl,
    FunDecl,
    FieldDecl,
    StructDecl,
    ConstDecl,
    InitDecl,
    EnumDecl,
    EnumBody,
    VariantDecl,
    VariantPayload,

    // Literals
    TrueLiteral,
    FalseLiteral,
    NumberLiteral,

    // Strings
    StringExpr,
    StringInterpolation,
    StringText,

    // Expressions
    NameRef,
    GroupExpr,
    BinaryExpr,
    UnaryExpr,
    CallExpr,
    MemberAccessExpr,
    ImplicitMemberAccessExpr,
    DerefExpr,
    SubscriptExpr,
    IsPatternExpr,

    BreakExpr,
    ContinueExpr,
    ReturnExpr,

    BlockExpr,
    IfExpr,

    SwitchExpr,
    SwitchSubject,
    SwitchBody,
    SwitchArm,
    SwitchArmPatternLabel,
    SwitchArmElseLabel,
    
    // Patterns
    NamePattern,
    LetPattern,
    
    // Clauses
    Arg,
    ArgList,
    Param,
    ParamList,
    TypeParam,
    TypeParamCopyRestriction,
    TypeParamList,

    ElseClause,
    TypeAnnotationClause,
    ReturnTypeAnnotation,
    InitializerClause,
    FunBody,
    ConditionClause,
    StructBody,
    Self,
    FunName,
    NamespaceName,
    SubscriptArgList,
}