using AxlCompiler.Symbols;

namespace AxlCompiler.Mir;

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

public static class OperatorKindExtensions
{
    extension(OperatorKind _)
    {
        public static OperatorKind? TryFrom(Intrinsic intrinsic) => intrinsic switch
        {
            Intrinsic.U8ToI32 => OperatorKind.U8ToI32,
            
            // Operators with overflow must be special cased by lowering.
            
            Intrinsic.AddI32Wrap => OperatorKind.AddI32Wrap,
            Intrinsic.SubI32Wrap => OperatorKind.SubI32Wrap,
            Intrinsic.DivFloorI32Uck => OperatorKind.DivFloorI32Uck,
            Intrinsic.ModFloorI32Uck => OperatorKind.ModFloorI32Uck,
            Intrinsic.MulI32Wrap => OperatorKind.MulI32Wrap,
            Intrinsic.EqualsI32 => OperatorKind.EqualsI32,
            Intrinsic.LessThanI32 => OperatorKind.LessThanI32,
            Intrinsic.I32ToF64 => OperatorKind.I32ToF64,
            Intrinsic.I32ToI64 => OperatorKind.I32ToI64,
            Intrinsic.WrapI32ToU8 => OperatorKind.WrapI32ToU8,
            
            Intrinsic.AddI64Wrap => OperatorKind.AddI64Wrap,
            Intrinsic.SubI64Wrap => OperatorKind.SubI64Wrap,
            Intrinsic.DivFloorI64Uck => OperatorKind.DivFloorI64Uck,
            Intrinsic.ModFloorI64Uck => OperatorKind.ModFloorI64Uck,
            Intrinsic.MulI64Wrap => OperatorKind.MulI64Wrap,
            Intrinsic.EqualsI64 => OperatorKind.EqualsI64,
            Intrinsic.LessThanI64 => OperatorKind.LessThanI64,
            Intrinsic.RoundI64ToF64 => OperatorKind.RoundI64ToF64, 
            Intrinsic.RoundI64ToF32 => OperatorKind.RoundI64ToF32, 
            Intrinsic.WrapI64ToI32 => OperatorKind.WrapI64ToI32,
            
            Intrinsic.NegF32 => OperatorKind.NegF32,
            Intrinsic.AddF32 => OperatorKind.AddF32,
            Intrinsic.SubF32 => OperatorKind.SubF32,
            Intrinsic.DivF32 => OperatorKind.DivF32,
            Intrinsic.MulF32 => OperatorKind.MulF32,
            Intrinsic.EqualsF32 => OperatorKind.EqualsF32,
            Intrinsic.LessThanF32 => OperatorKind.LessThanF32,

            Intrinsic.NegF64 => OperatorKind.NegF64,
            Intrinsic.AddF64 => OperatorKind.AddF64,
            Intrinsic.SubF64 => OperatorKind.SubF64,
            Intrinsic.DivF64 => OperatorKind.DivF64,
            Intrinsic.MulF64 => OperatorKind.MulF64,
            Intrinsic.EqualsF64 => OperatorKind.EqualsF64,
            Intrinsic.LessThanF64 => OperatorKind.LessThanF64,
            Intrinsic.FloorF64 => OperatorKind.FloorF64,
            Intrinsic.CeilF64 => OperatorKind.CeilF64,
            Intrinsic.TruncF64 => OperatorKind.TruncF64,
            Intrinsic.RoundTiesEvenF64 => OperatorKind.RoundTiesEvenF64,
            Intrinsic.TruncF64ToI64Uck => OperatorKind.TruncF64ToI64Uck,
            
            Intrinsic.NotBool => OperatorKind.NotBool,
            Intrinsic.EqualsBool => OperatorKind.EqualsBool,
            
            _ => null,
        };
    }
}

public static class OperatorWithOverflowKindExtensions
{
    extension(OperatorWithOverflowKind _)
    {
        public static OperatorWithOverflowKind? TryFrom(Intrinsic intrinsic) => intrinsic switch
        {
            Intrinsic.AddI32Ovf => OperatorWithOverflowKind.AddI32Ovf,
            Intrinsic.SubI32Ovf => OperatorWithOverflowKind.SubI32Ovf,
            Intrinsic.MulI32Ovf => OperatorWithOverflowKind.MulI32Ovf,
            Intrinsic.AddI64Ovf => OperatorWithOverflowKind.AddI64Ovf,
            Intrinsic.SubI64Ovf => OperatorWithOverflowKind.SubI64Ovf,
            Intrinsic.MulI64Ovf => OperatorWithOverflowKind.MulI64Ovf,
            _ => null,
        };
    }
}