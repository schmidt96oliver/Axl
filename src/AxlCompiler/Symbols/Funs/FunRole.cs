namespace AxlCompiler.Symbols;

public enum FunRole
{
    /// <summary>
    /// The fun has no special role.
    /// </summary>
    None,

    /// <summary>
    /// The fun is an operator.
    /// </summary>
    Operator,

    /// <summary>
    /// The fun is an initializer.
    /// </summary>
    Init,
    
    /// <summary>
    /// The fun is handled internally by the compiler.
    /// </summary>
    Magic,
}