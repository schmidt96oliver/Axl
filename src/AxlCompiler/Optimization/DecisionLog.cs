using System.Text;
using AxlCompiler.Mir;

namespace AxlCompiler.Optimization;

public sealed class DecisionLog
{
    private readonly Dictionary<string, List<string>> _decisions = [];
    
    public void Log<T>(T _, string message)
    {
        var passName = typeof(T).Name;
        if (_decisions.TryGetValue(passName, out var decisions))
            decisions.Add(message);
        else
            _decisions[passName] = [message];
    }
    
    public void Log<TPass>(TPass self, MutMirFunction function, Func<MirFormatter, string> makeMessage)
        => Log(self, $"{function.DisplayName} => " + makeMessage(new MirFormatter(function)));

    public string DisplayText()
    {
        var builder = new StringBuilder();
        foreach (var kvp in _decisions)
        {
            builder.AppendLine($"Decisions by '{kvp.Key}':");
            foreach (var decision in kvp.Value)
            {
                builder.Append("  ");
                builder.AppendLine(decision);
            }
        }

        return builder.ToString();
    }

    public IEnumerable<string> DecisionOf<TPass>()
    {
        var passName = typeof(TPass).Name;
        return _decisions.GetValueOrDefault(passName) ?? []; 
    }
}