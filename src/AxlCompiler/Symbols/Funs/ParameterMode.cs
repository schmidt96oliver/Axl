namespace AxlCompiler.Symbols;

public enum ParameterMode
{
    /// <summary>
    /// The parameter place can only be looked at and
    /// is not owned by the callee.
    /// </summary>
    Borrowed,
    
    /// <summary>
    /// The caller passes it's variable as a reference
    /// but is not owned by the callee.
    /// </summary>
    Mut,
    
    /// <summary>
    /// The callee owns this place.
    /// </summary>
    Owned,
}