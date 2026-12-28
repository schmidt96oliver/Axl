namespace AxlCompiler.Mir;

public union Magic(BinderMagic, LowererMagic, OperatorKind, OperatorWithOverflowKind, VmCallKind);

public enum BinderMagic
{
    TypeNameOf,
}

public enum LowererMagic
{
    Panic,
    Assert,
    Require
}

public enum VmCallKind
{
    I32ToUtf8,
    I64ToUtf8,
    F32ToUtf8,
    F64ToUtf8,

    NewUnfilledArray,
    ArrayGetUck,
    ArraySetUck,
    ArrayLength,
    ArrayCopyUck,
    
    WriteFile,
    ReadFile,
}

public static class VmCallKindExtensions
{
    extension(VmCallKind kind)
    {
        public bool IsParameterOwned(int index) => kind switch
        {
            VmCallKind.ArraySetUck => index == 2, // The value is owned

            _ => false,
        };
    }
}

public enum OperatorKind
{
    U8ToI32,
    WrapI32ToU8,
    
    AddI32Wrap,
    SubI32Wrap,
    DivFloorI32Uck,
    ModFloorI32Uck,
    MulI32Wrap,
    EqualsI32,
    LessThanI32,
    I32ToF64,
    I32ToI64,

    AddI64Wrap,
    SubI64Wrap,
    DivFloorI64Uck,
    ModFloorI64Uck,
    MulI64Wrap,
    EqualsI64,
    LessThanI64,
    RoundI64ToF64,
    RoundI64ToF32,
    WrapI64ToI32,
    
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
    FloorF64,
    CeilF64,
    TruncF64,
    RoundTiesEvenF64,
    TruncF64ToI64Uck,

    NotBool,
    EqualsBool,
}

public enum OperatorWithOverflowKind
{
    AddI32Ovf,
    SubI32Ovf,
    MulI32Ovf,
    AddI64Ovf,
    SubI64Ovf,
    MulI64Ovf,
}