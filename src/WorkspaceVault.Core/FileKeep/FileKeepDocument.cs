using System.Text;

namespace WorkspaceVault.Core.FileKeep;

/// <summary>
/// Reads/writes a <c>.filekeep</c> file. Line format:
/// <code>
///   # comment
///   + path/to/file
///   + path/to/dir/**/*
///   - path/to/excluded/**/*
/// </code>
/// Blank lines and lines starting with <c>#</c> are ignored.
/// </summary>
public static class FileKeepDocument
{
    public const string FileName = ".filekeep";

    private const string DirSuffix = "/**/*";

    public static List<FileKeepRule> Parse(string content)
    {
        var rules = new List<FileKeepRule>();
        using var reader = new StringReader(content);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var t = line.Trim();
            if (t.Length == 0 || t.StartsWith('#')) continue;

            bool include;
            if (t.StartsWith("+ ") || t == "+") { include = true; t = t.Length > 1 ? t[2..].Trim() : ""; }
            else if (t.StartsWith("- ") || t == "-") { include = false; t = t.Length > 1 ? t[2..].Trim() : ""; }
            else continue;

            if (t.Length == 0) continue;

            var norm = t.Replace('\\', '/');
            FileKeepKind kind;
            string path;
            if (norm.EndsWith(DirSuffix))
            {
                kind = FileKeepKind.Directory;
                path = norm[..^DirSuffix.Length];
            }
            else if (ContainsGlob(norm))
            {
                kind = FileKeepKind.Raw;
                path = norm;
            }
            else
            {
                kind = FileKeepKind.File;
                path = norm;
            }

            rules.Add(new FileKeepRule(include, kind, path, norm));
        }
        return rules;
    }

    public static string Serialize(IEnumerable<FileKeepRule> rules, string? header = null)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrEmpty(header))
        {
            foreach (var line in header.Split('\n'))
                sb.Append("# ").AppendLine(line.TrimEnd('\r'));
            sb.AppendLine();
        }
        foreach (var r in rules)
            sb.AppendLine(r.ToString());
        return sb.ToString();
    }

    public static List<FileKeepRule> Load(string directory)
    {
        var path = Path.Combine(directory, FileName);
        if (!File.Exists(path)) return new();
        return Parse(File.ReadAllText(path));
    }

    public static async Task<List<FileKeepRule>> LoadAsync(string directory, CancellationToken ct = default)
    {
        var path = Path.Combine(directory, FileName);
        if (!File.Exists(path)) return new();
        var text = await File.ReadAllTextAsync(path, ct);
        return Parse(text);
    }

    public static Task SaveAsync(string directory, IEnumerable<FileKeepRule> rules, string? header = null, CancellationToken ct = default)
    {
        var path = Path.Combine(directory, FileName);
        return File.WriteAllTextAsync(path, Serialize(rules, header), ct);
    }

    private static bool ContainsGlob(string s) =>
        s.Contains('*') || s.Contains('?') || s.Contains('[');
}
