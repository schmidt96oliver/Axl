using System.Text;
using AxlCompiler;
using AxlCompiler.Diagnostics;
using AxlCompiler.Mir.Interpreter;
using AxlCompiler.Taxl;
using AxlCompiler.Text;

if (args is not ["run", var path])
{
    Console.WriteLine("Only valid command is 'run PATH'");
    return;
}

var extension = Path.GetExtension(path);
if (!File.Exists(path) || extension is not (".taxl" or ".axl"))
{
    Console.WriteLine($"File '{path}' does not exist or is not a valid axl/taxl file.");
    return;
}

var sourceText = SourceText.LoadFile(path);
var testFile = extension is ".taxl" ? TaxlFile.From(sourceText) : null;

var compilation = (testFile is not null ? Compilation.From(testFile) : Compilation.From([sourceText]))
    .WithBaseLibrary();
    
if (compilation.Scripts.Length == 0)
{
    Console.WriteLine("File contains no script.");
    return;
}

var result = compilation.Build(compilation.Scripts[0]);

var workingDirectory = Path.GetDirectoryName(path);

if (result.Diagnostics.Length > 0)
{
    Console.WriteLine(result.Diagnostics.Format(workingDirectory, testFile is not null
        ? l => testFile.TryMapToTestFile(l) ?? l
        : l => l));
    
    if (result.IsSuccessful)
        Console.WriteLine("------");
    else
        return;
}

Console.InputEncoding = Encoding.UTF8;
Console.OutputEncoding = Encoding.UTF8;
var context = new MiriContext(StdIn: Console.OpenStandardInput(),
    StdOut: Console.OpenStandardOutput(),
    StdErr: Console.OpenStandardError(),
    Fuel: null,
    TryGetConstEvaluation: null,
    Benchmark: new MiriRecorder(recordArrayCopies: true));
Miri.Run(result.Program!, context);

Console.WriteLine();
Console.WriteLine($"[BENCHMARK: {context.Benchmark!.ExecutedInstructions} instructions, {
context.Benchmark!.ExecutedCalls} calls, {
context.Benchmark!.Allocations} allocations, {
context.Benchmark!.UsedFuel} used fuel]");
Console.WriteLine($"{context.Benchmark!.CopiedArrays} array copies at:");

foreach (var copy in context.Benchmark!.ArrayCopies.Take(15))
{
    Console.WriteLine($"  {copy.Array} shared at ==> " + string.Join(" | ", copy.ShareLocations));
}