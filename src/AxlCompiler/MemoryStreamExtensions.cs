using System.Text;

namespace AxlCompiler;

public static class MemoryStreamExtensions
{
    extension(MemoryStream stream)
    {
        public string Utf8String()
        {
            var buffer = stream.GetBuffer();
            return Encoding.UTF8.GetString(buffer, 0, (int)stream.Length);
        }
    }
}