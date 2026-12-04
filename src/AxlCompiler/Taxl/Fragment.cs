using AxlCompiler.Text;

namespace AxlCompiler.Taxl;

public sealed record Fragment(SourceLocation Location)
{
    public SourceText SourceText
    {
        get
        {
            field ??= SourceText.From(Location.Text.ToString());
            return field;
        }
    }
}