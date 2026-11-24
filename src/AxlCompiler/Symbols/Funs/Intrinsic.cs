namespace AxlCompiler.Symbols;

public enum Intrinsic
{
    // !! When adding intrinsics, also adjust OperatorKind and VmCallKind in Lowering !!
    
    WidenU8ToI32,
    TruncateI32ToU8,
    
    I32ToUtf8,
    I64ToUtf8,
    F32ToUtf8,
    F64ToUtf8,
    
    AddWrappedI32,
    SubWrappedI32,
    DivUncheckedI32,
    MulWrappedI32,
    EqualsI32,
    LessThanI32,
    
    AddWrappedI64,
    SubWrappedI64,
    DivUncheckedI64,
    MulWrappedI64,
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
    
    Panic,
    
    UnsafeMutBufferNewUninitialized,
    UnsafeMutBufferAtUnchecked,
    UnsafeMutBufferLength,
    UnsafeMutBufferCopyIntoUnchecked,
    WriteFileUnchecked,
    ReadFileUnchecked,
}