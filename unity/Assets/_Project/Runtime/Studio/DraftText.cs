using System.IO;
using System.Text;

namespace Hxls.Player
{
    // Both Studio and Sim count the original bytes, including any UTF-8 BOM.
    internal static class DraftText
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        private static void CheckSize(long bytes)
        {
            if (bytes > 64 * 1024) throw new InvalidDataException("Draft exceeds 64 KiB.");
        }

        internal static string Read(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            CheckSize(stream.Length);
            using var reader = new StreamReader(stream, Utf8, detectEncodingFromByteOrderMarks: false);
            return reader.ReadToEnd().TrimStart('\uFEFF');
        }

        internal static byte[] Encode(string source)
        {
            byte[] bytes = Utf8.GetBytes(source);
            CheckSize(bytes.Length);
            return bytes;
        }
    }
}
