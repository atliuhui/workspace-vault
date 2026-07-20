using System.Text;

namespace WorkspaceVault.Core.Scanners;

/// <summary>
/// Minimal reader for the Bencode subset used by Resilio Sync's
/// <c>.sync/FolderType</c> file. Only supports top-level dictionaries with
/// int / string / list / dict values; unknown values are skipped.
/// </summary>
internal static class BencodeReader
{
    /// <summary>Parse the top-level dictionary from <paramref name="bytes"/>.
    /// Returns a dictionary whose values are <c>long</c>, <c>string</c>,
    /// nested <c>Dictionary&lt;string, object&gt;</c>, or <c>List&lt;object&gt;</c>.
    /// Returns <c>null</c> on any parse failure.</summary>
    public static Dictionary<string, object>? TryReadDict(byte[] bytes)
    {
        try
        {
            int i = 0;
            var value = ReadAny(bytes, ref i);
            return value as Dictionary<string, object>;
        }
        catch { return null; }
    }

    private static object ReadAny(byte[] b, ref int i)
    {
        if (i >= b.Length) throw new FormatException("EOF");
        return b[i] switch
        {
            (byte)'i' => ReadInt(b, ref i),
            (byte)'l' => ReadList(b, ref i),
            (byte)'d' => ReadDict(b, ref i),
            _ => ReadString(b, ref i),
        };
    }

    private static long ReadInt(byte[] b, ref int i)
    {
        i++; // consume 'i'
        int start = i;
        while (i < b.Length && b[i] != (byte)'e') i++;
        if (i >= b.Length) throw new FormatException("unterminated int");
        var s = Encoding.ASCII.GetString(b, start, i - start);
        i++; // consume 'e'
        return long.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string ReadString(byte[] b, ref int i)
    {
        int lenStart = i;
        while (i < b.Length && b[i] != (byte)':') i++;
        if (i >= b.Length) throw new FormatException("bad string");
        var lenStr = Encoding.ASCII.GetString(b, lenStart, i - lenStart);
        int len = int.Parse(lenStr, System.Globalization.CultureInfo.InvariantCulture);
        i++; // consume ':'
        if (i + len > b.Length) throw new FormatException("string too short");
        var s = Encoding.UTF8.GetString(b, i, len);
        i += len;
        return s;
    }

    private static List<object> ReadList(byte[] b, ref int i)
    {
        i++; // consume 'l'
        var list = new List<object>();
        while (i < b.Length && b[i] != (byte)'e')
            list.Add(ReadAny(b, ref i));
        if (i >= b.Length) throw new FormatException("unterminated list");
        i++; // consume 'e'
        return list;
    }

    private static Dictionary<string, object> ReadDict(byte[] b, ref int i)
    {
        i++; // consume 'd'
        var dict = new Dictionary<string, object>(StringComparer.Ordinal);
        while (i < b.Length && b[i] != (byte)'e')
        {
            var key = ReadString(b, ref i);
            var value = ReadAny(b, ref i);
            dict[key] = value;
        }
        if (i >= b.Length) throw new FormatException("unterminated dict");
        i++; // consume 'e'
        return dict;
    }
}
