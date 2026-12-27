namespace AxlCompiler.Interpreter;

public sealed class PanicException(string message) : Exception(message);