using System.Globalization;
using System.IO;
using System.Text;

namespace NotepadMM;

internal enum FileEncoding { Utf8, Utf8Bom, Utf16Le, Utf16Be, Ansi }

/// <summary>Reads and writes a text file keeping the encoding it was found with.</summary>
internal static class TextFile
{
    private static Encoding Ansi => Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.ANSICodePage);

    public static string Label(FileEncoding encoding) => encoding switch
    {
        FileEncoding.Utf8 => "UTF-8",
        FileEncoding.Utf8Bom => "UTF-8 BOM",
        FileEncoding.Utf16Le => "UTF-16 LE",
        FileEncoding.Utf16Be => "UTF-16 BE",
        _ => "ANSI"
    };

    public static (string Text, FileEncoding Encoding) Read(string path)
    {
        byte[] b = File.ReadAllBytes(path);
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return (Encoding.UTF8.GetString(b, 3, b.Length - 3), FileEncoding.Utf8Bom);
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return (Encoding.Unicode.GetString(b, 2, b.Length - 2), FileEncoding.Utf16Le);
        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return (Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2), FileEncoding.Utf16Be);
        try
        {
            // Without a mark at the start: UTF-8 when every byte is valid UTF-8, otherwise the code page of Windows.
            return (new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(b), FileEncoding.Utf8);
        }
        catch (DecoderFallbackException)
        {
            return (Ansi.GetString(b), FileEncoding.Ansi);
        }
    }

    public static void Write(string path, string text, FileEncoding encoding)
    {
        Encoding e = encoding switch
        {
            FileEncoding.Utf8 => new UTF8Encoding(false),
            FileEncoding.Utf8Bom => new UTF8Encoding(true),
            FileEncoding.Utf16Le => new UnicodeEncoding(bigEndian: false, byteOrderMark: true),
            FileEncoding.Utf16Be => new UnicodeEncoding(bigEndian: true, byteOrderMark: true),
            _ => Ansi
        };
        File.WriteAllText(path, text, e);
    }
}
