using AxlCompiler;
using AxlCompiler.Diagnostics;
using AxlCompiler.Mir;
using AxlCompiler.Mir.Interpreter;
using AxlCompiler.Testing;
using AxlCompiler.Text;

var testDirectory = Path.Combine("..", "..", "..", "..", "src", "AxlCompiler");
var testFilePath = Path.Combine(testDirectory, "test.taxl");

var sourceText = SourceText.LoadFile(testFilePath);
var testFile = Path.GetExtension(testFilePath) is ".taxl"
    ? TestFile.From(sourceText)
    : null;
var compilation = Compilation
    .From(testFile is not null
        ? testFile.Fragments.Select(f => f.SourceText)
        : [sourceText])
    .WithBaseLibrary();

if (compilation.Scripts.Length != 1)
{
    Console.WriteLine($"Compilation has {compilation.SyntaxTrees.Length} scripts, but can only run 1.");
    return;
}

var result = compilation.Build(compilation.Scripts[0]);

result.Diagnostics.Print(testDirectory, testFile is not null
    ? l => testFile.TryMapToTestFile(l) ?? l
    : l => l);
foreach (var diagnostic in result.Diagnostics)
{
    Console.WriteLine(testFile is not null
        ? diagnostic.Print(testDirectory,
            l => testFile.TryMapToTestFile(l) ?? l)
        : diagnostic.Print(testDirectory));
}

if (!result.IsSuccessful)
    return;

Console.WriteLine("---------------");
Console.WriteLine("--- LOWERED ---");
Console.WriteLine("---------------");

foreach (var fun in compilation.AllFuns.Select(compilation.GetLoweredFunBody))
{
    Console.WriteLine(fun.MirFunction.Print());
    Console.WriteLine();
}

Console.WriteLine("---------------");
Console.WriteLine("--- FINAL ---");
Console.WriteLine("---------------");

foreach (var fun in result.Program!.MirFunctions.Where(f => !f.DisplayName.StartsWith("Base")).OrderBy(f => f.DisplayName, StringComparer.Ordinal))
{
    Console.WriteLine(fun.Print());
    Console.WriteLine();
}

Console.WriteLine("----------------");
var context = new MiriContext(compilation.BaseLibrary.Unit, Console.Out, Console.Error, 
    Fuel: null,
    null);
Miri.Run(result.Program!, context);