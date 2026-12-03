namespace AxlCompiler.Symbols;

public enum Intrinsic
{
    //!! When adding intrinsics, also adjust OperatorKind and VmCallKind in Lowering !!
    Panic,
    Assert,
    Require,
    
    BufferNew,
    BufferAt,
    BufferLength,
    BufferCopy,
    BufferFreeze,
    WriteFile,
    ReadFile,
    
    // --- Operators
    
    WidenU8ToI32,
    TruncateI32ToU8,
    
    I32ToUtf8,
    I64ToUtf8,
    F32ToUtf8,
    F64ToUtf8,
    
    AddI32Wrap,
    AddI32Ovf,
    SubI32Wrap,
    SubI32Ovf,
    DivFloorI32Uck,
    ModFloorI32Uck,
    MulI32Wrap,
    MulI32Ovf,
    EqualsI32,
    LessThanI32,
    
    AddI64Wrap,
    AddI64Ovf,
    SubI64Wrap,
    SubI64Ovf,
    DivFloorI64Uck,
    ModFloorI64Uck,
    MulI64Wrap,
    MulI64Ovf,
    EqualsI64,
    LessThanI64,
    
    NegF32,
    AddF32,
    SubF32,
    DivF32,
    MulF32,
    EqualsF32,
    LessThanF32,
    
    NegF64,
    AddF64,
    SubF64,
    DivF64,
    MulF64,
    EqualsF64,
    LessThanF64,
    
    NotBool,
    EqualsBool,
}