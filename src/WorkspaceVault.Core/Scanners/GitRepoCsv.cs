using System.Text;

namespace WorkspaceVault.Core.Scanners;

/// <summary>UTF-8 CSV read/write for the GitRepo scanner.</summary>
public static class GitRepoCsv
{
    private const string Header = "relative_path,remote_url,branch,commit_sha";

    public static IReadOnlyList<GitRepoRecord> ReadOrEmpty(string path)
    {
        var list = new List<GitRepoRecord>();
        if (!File.Exists(path)) return list;

        using var reader = new StreamReader(path, Encoding.UTF8);
        var header = reader.ReadLine();
        if (header is null) return list;
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0) continue;
            var cells = Parse(line);
            if (cells.Count < 4) continue;
            list.Add(new GitRepoRecord(cells[0], cells[1], cells[2], cells[3]));
        }
        return list;
    }

    public static void Write(string path, IEnumerable<GitRepoRecord> rows)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var sb = new StringBuilder();
        sb.AppendLine(Header);
        foreach (var r in rows)
            sb.AppendLine(string.Join(',', Encode(r.RelativePath), Encode(r.RemoteUrl), Encode(r.Branch), Encode(r.CommitSha)));

        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    }

    private static string Encode(string s)
    {
        if (s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0) return s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>Minimal RFC-4180 line parser — sufficient for our own writer's output.</summary>
    private static List<string> Parse(string line)
    {
        var cells = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;
        for (int i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else inQuotes = false;
                }
                else sb.Append(c);
            }
            else
            {
                if (c == ',') { cells.Add(sb.ToString()); sb.Clear(); }
                else if (c == '"' && sb.Length == 0) inQuotes = true;
                else sb.Append(c);
            }
        }
        cells.Add(sb.ToString());
        return cells;
    }
}
