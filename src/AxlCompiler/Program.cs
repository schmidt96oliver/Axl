using System.Text;
using AxlCompiler;
using AxlCompiler.Diagnostics;
using AxlCompiler.Interpreter;
using AxlCompiler.Optimization;
using AxlCompiler.Taxl;
using AxlCompiler.Text;
// ReSharper disable VariableHidesOuterVariable
#pragma warning disable CS8321 // Local function is declared but never used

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

// Run optimizer on our own, so we can print benchmarks in between.
var result = compilation.Build(compilation.Scripts[0], BuildOptions.Cleaned);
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

// First run straight to console but recorded
var stdIn = new RecordingStream(Console.OpenStandardInput());
var stdOut = new RecordingStream(Console.OpenStandardOutput());
var stdErr = new RecordingStream(Console.OpenStandardError());

var recorder = new MiriRecorder(recordArrayCopies: false);
var context = new MiriContext(stdIn, stdOut, stdErr, Recorder: recorder);
Miri.Run(result.Program!, context);
var outputString = Encoding.UTF8.GetString(stdOut.Bytes);

Console.WriteLine();
Console.WriteLine("-------------------------");

if (stdIn.Bytes.Length > 0 || stdErr.Bytes.Length > 0)
{
    Console.WriteLine(FormatBenchmarks(recorder, baseline: null));
    Console.WriteLine("No optimization run, because program hat input or error output.");
    return;
}

// --- Run each optimization!
var benchmarks = new List<(string, string)> { ("Baseline", FormatBenchmarks(recorder, baseline: null)) };

var optimizer = new Optimizer();
optimizer.AfterPass += d =>
{
    var output = new MemoryStream();
    var optRecorder = new MiriRecorder();
    var optContext = new MiriContext(Stream.Null, output, Stream.Null, Recorder: optRecorder);
    Miri.Run(d.Program, optContext);
    
    benchmarks.Add((d.PassName, FormatBenchmarks(optRecorder, baseline: recorder)));
    
    if (output.Utf8String() != outputString)
    {
        Console.WriteLine($" !!! Output differs after { d.PassName } !!! Got: ");
        Console.WriteLine(output.Utf8String());
        Console.WriteLine();
    }

};
optimizer.Run(result.Program!);

var padding = benchmarks.Max(b => b.Item1.Length);
foreach (var item in benchmarks)
    Console.WriteLine($"{ item.Item1.PadRight(padding) }: { item.Item2 }");

void PrintArrayShares(MiriRecorder recorder)
{
    foreach (var copy in recorder.ArrayCopies.Take(15))
    {
        Console.WriteLine($"  {copy.Array} shared at ==> " + string.Join(" | ", copy.ShareLocations));
    }
}

string FormatBenchmarks(MiriRecorder recorder, MiriRecorder? baseline)
{
    var builder = new StringBuilder();
    builder.Append($"instructions: { Format(recorder.ExecutedInstructions, baseline?.ExecutedInstructions) } ");
    builder.Append($"calls: { Format(recorder.ExecutedCalls, baseline?.ExecutedCalls) } ");
    builder.Append($"copied arrays: { Format(recorder.CopiedArrays, baseline?.CopiedArrays) } ");
    builder.Append($"allocations: { Format(recorder.Allocations, baseline?.Allocations) } ");
    builder.Append($"fuel use: { Format(recorder.UsedFuel, baseline?.UsedFuel) }");
    return builder.ToString();

    string Format(int benchmark, int? baseline)
    {
        var percentage = baseline is { } actualBaseLine
            ? actualBaseLine == 0 ? -1 : (int)(((double)benchmark / actualBaseLine) * 100)
            : 100;
        return $"{benchmark,-4} ({percentage,-3}%)";
    }
}

public sealed class RecordingStream(Stream inner) : Stream
{
    private readonly List<byte[]> _chunks = [];

    public byte[] Bytes => [.. _chunks.SelectMany(c => c)];

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = inner.Read(buffer, offset, count);
        _chunks.Add(buffer[offset..(offset + read)]);
        return read;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        inner.Write(buffer, offset, count);
        _chunks.Add(buffer[offset..(offset + count)]);
    }

    public override void Flush() => inner.Flush();
    public override bool CanRead => inner.CanRead;
    public override bool CanWrite => inner.CanWrite;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}