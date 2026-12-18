namespace AxlCompiler.Syntax;

public enum Precedence
{
    // Ordered from lowest to highest, so the int value can be used 
    // for comparison.
    Assign,

    LogicOr,
    LogicAnd,

    
    Comparison,

    IsPattern,
    
    // Range can naturally sit below + and *, because `1+2..3+1` has no
    // other useful interpretation.
    Range,
    
    Sum,
    Factor,
    

    LogicNot,
    Negate,

    Reference,
    ArgList,
    Dot,
}