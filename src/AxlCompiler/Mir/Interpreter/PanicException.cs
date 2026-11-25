namespace AxlCompiler.Mir.Interpreter;

public sealed class PanicException(string message) : Exception(message);