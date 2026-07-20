using System.Text.RegularExpressions;

namespace WorkspaceVault.Core.Scanners;

/// <summary>
/// Recursively finds git working copies below a root directory and extracts
/// the fields required by the GitRepo scanner CSV (remote origin URL,
/// current branch, commit sha of HEAD). Filesystem-only: does not shell out
/// to <c>git</c>.
/// </summary>
public static class GitRepoScanner
{
    /// <summary>Scan <paramref name="rootPath"/> for repos. Result paths are
    /// relative to <paramref name="rootPath"/>, forward-slash separated.</summary>
    public static IReadOnlyList<GitRepoRecord> Scan(string rootPath)
    {
        var results = new List<GitRepoRecord>();
        rootPath = Utils.PathVars.Expand(rootPath);
        if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
            return results;

        Walk(new DirectoryInfo(rootPath), rootPath, results);
        results.Sort((a, b) => string.CompareOrdinal(a.RelativePath, b.RelativePath));
        return results;
    }

    private static void Walk(DirectoryInfo dir, string root, List<GitRepoRecord> sink)
    {
        // Every subdirectory that contains a `.git/` marker is a working copy.
        // We do not recurse into found repos or into `.git/` directories.
        var gitDir = Path.Combine(dir.FullName, ".git");
        if (Directory.Exists(gitDir))
        {
            sink.Add(BuildRecord(root, dir.FullName, gitDir));
            return;
        }

        DirectoryInfo[] children;
        try { children = dir.GetDirectories(); }
        catch { return; }

        foreach (var child in children)
        {
            // Skip hidden system dirs that are unlikely to contain repos.
            if ((child.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            if (child.Name is ".git") continue;
            Walk(child, root, sink);
        }
    }

    private static GitRepoRecord BuildRecord(string root, string repoPath, string gitDir)
    {
        var rel = Path.GetRelativePath(root, repoPath).Replace('\\', '/');
        var remote = TryReadRemoteOrigin(gitDir);
        var (branch, sha) = TryReadHead(gitDir);
        return new GitRepoRecord(rel, remote, branch, sha);
    }

    private static string TryReadRemoteOrigin(string gitDir)
    {
        var cfg = Path.Combine(gitDir, "config");
        if (!File.Exists(cfg)) return string.Empty;
        try
        {
            var text = File.ReadAllText(cfg);
            // [remote "origin"] ... url = <value>
            var m = Regex.Match(
                text,
                """\[remote\s+"origin"\][^\[]*?url\s*=\s*(?<u>[^\r\n]+)""",
                RegexOptions.Singleline);
            return m.Success ? m.Groups["u"].Value.Trim() : string.Empty;
        }
        catch { return string.Empty; }
    }

    /// <summary>Reads .git/HEAD and resolves branch + commit sha.</summary>
    private static (string branch, string sha) TryReadHead(string gitDir)
    {
        var head = Path.Combine(gitDir, "HEAD");
        if (!File.Exists(head)) return (string.Empty, string.Empty);
        try
        {
            var raw = File.ReadAllText(head).Trim();
            if (raw.StartsWith("ref:", StringComparison.Ordinal))
            {
                var refPath = raw.Substring(4).Trim(); // e.g. refs/heads/main
                var branch = refPath.StartsWith("refs/heads/", StringComparison.Ordinal)
                    ? refPath.Substring("refs/heads/".Length)
                    : string.Empty;
                var sha = ResolveRef(gitDir, refPath);
                return (branch, sha);
            }
            // Detached HEAD: the file contains the sha itself.
            return (string.Empty, raw.Length >= 40 ? raw.Substring(0, 40) : raw);
        }
        catch { return (string.Empty, string.Empty); }
    }

    private static string ResolveRef(string gitDir, string refPath)
    {
        // Loose ref file first.
        var loose = Path.Combine(gitDir, refPath.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(loose))
        {
            try
            {
                var s = File.ReadAllText(loose).Trim();
                if (s.Length >= 40) return s.Substring(0, 40);
            }
            catch { }
        }
        // Fall back to packed-refs.
        var packed = Path.Combine(gitDir, "packed-refs");
        if (File.Exists(packed))
        {
            try
            {
                foreach (var line in File.ReadLines(packed))
                {
                    if (line.Length == 0 || line[0] == '#' || line[0] == '^') continue;
                    var sp = line.IndexOf(' ');
                    if (sp <= 0) continue;
                    if (line.Substring(sp + 1).Trim() == refPath)
                        return line.Substring(0, sp).Trim();
                }
            }
            catch { }
        }
        return string.Empty;
    }
}
