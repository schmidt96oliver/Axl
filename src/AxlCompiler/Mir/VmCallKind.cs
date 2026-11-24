using AxlCompiler.Symbols;

namespace AxlCompiler.Mir;

public enum VmCallKind
{
    I32ToUtf8,
    I64ToUtf8,
    F32ToUtf8,
    F64ToUtf8,

    Panic,
    
    UnsafeMutBufferNewUninitialized,
    UnsafeMutBufferAtUnchecked,
    UnsafeMutBufferLength,
    
    /// <summary>
    /// (self: UnsafeMutBuffer[T], target: UnsafeMutBuffer[T], targetStart: I32, sourceStart: I32, length: I32, elementSize: I32)
    /// </summary>
    UnsafeMutBufferCopyIntoUnchecked,
    
    /// <summary>
    /// (handle: I32, buffer: UnsafeMutBuffer[U8], start: I32, length: I32): I32
    /// </summary>
    WriteFileUnchecked,
    
    /// <summary>
    /// (handle: I32, buffer: UnsafeMutBuffer[U8], start: I32, length: I32): I32
    /// </summary>
    ReadFileUnchecked,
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
            
            Intrinsic.UnsafeMutBufferNewUninitialized => VmCallKind.UnsafeMutBufferNewUninitialized,
            Intrinsic.UnsafeMutBufferAtUnchecked => VmCallKind.UnsafeMutBufferAtUnchecked,
            Intrinsic.UnsafeMutBufferLength => VmCallKind.UnsafeMutBufferLength,
            Intrinsic.UnsafeMutBufferCopyIntoUnchecked => VmCallKind.UnsafeMutBufferCopyIntoUnchecked,

            Intrinsic.WriteFileUnchecked => VmCallKind.WriteFileUnchecked,
            Intrinsic.ReadFileUnchecked => VmCallKind.ReadFileUnchecked,
            
            _ => null,
        };
    }
}