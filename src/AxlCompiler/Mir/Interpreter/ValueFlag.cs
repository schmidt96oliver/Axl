namespace AxlCompiler.Mir.Interpreter;

public enum ValueFlag
{
    /// <summary>
    /// The value is owned. It may be read from and written to.
    /// </summary>
    Owned,
    
    /// <summary>
    /// The value is borrowed. It may be read from but not written to.
    /// </summary>
    Borrowed,
    
    /// <summary>
    /// The value is moved. It must not be accessed.
    /// </summary>
    Moved,
}