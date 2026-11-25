using AxlCompiler.Symbols;

namespace AxlCompiler.Mir;

public enum VmCallKind
{
    I32ToUtf8,
    I64ToUtf8,
    F32ToUtf8,
    F64ToUtf8,

    Panic,

    BufferNew,
    BufferAt,
    BufferLength,
    BufferCopy,
    BufferFreeze,
    WriteFile,
    ReadFile,
}

public static class VmCallExtensions
{
    extension(VmCallKind _)
    {
        public static VmCallKind? TryFrom(Intrinsic intrinsic) => intrinsic switch
        {
            Intrinsic.I32ToUtf8 => VmCallKind.I32ToUtf8,
            Intrinsic.I64ToUtf8 => VmCallKind.I64ToUtf8,
            Intrinsic.F32ToUtf8 => VmCallKind.F32ToUtf8,
            Intrinsic.F64ToUtf8 => VmCallKind.F64ToUtf8,

            Intrinsic.Panic => VmCallKind.Panic,
            
            Intrinsic.BufferNew => VmCallKind.BufferNew,
            Intrinsic.BufferAt => VmCallKind.BufferAt,
            Intrinsic.BufferLength => VmCallKind.BufferLength,
            Intrinsic.BufferCopy => VmCallKind.BufferCopy,
            Intrinsic.BufferFreeze => VmCallKind.BufferFreeze,

            Intrinsic.WriteFile => VmCallKind.WriteFile,
            Intrinsic.ReadFile => VmCallKind.ReadFile,
            
            _ => null,
        };
    }
}