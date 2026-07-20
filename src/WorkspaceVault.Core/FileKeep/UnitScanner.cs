namespace WorkspaceVault.Core.FileKeep;

/// <summary>
/// Walks a source directory and yields every directory that contains a
/// <c>.filekeep</c> file. Nested units are supported: the walk continues
/// descending past a marker so inner <c>.filekeep</c> files are discovered too.
/// Each unit governs items that don't fall inside a nested unit.
/// </summary>
public static class UnitScanner
{
    // Directories we never descend into. Keeps the walk fast on real repos.
    private static readonly HashSet<string> SkipDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".hg", ".svn", "node_modules", ".venv", "venv", "__pycache__",
        "bin", "obj", ".vs", ".idea", ".gradle", "target", "dist", "build",
    };

    public static IEnumerable<string> DiscoverUnits(string sourcePath)
    {
        if (!Directory.Exists(sourcePath)) yield break;
        var stack = new Stack<string>();
        stack.Push(sourcePath);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            if (File.Exists(Path.Combine(dir, FileKeepDocument.FileName)))
                yield return dir;
            IEnumerable<string> children;
            try { children = Directory.EnumerateDirectories(dir); }
            catch { continue; }
            foreach (var child in children)
            {
                var name = Path.GetFileName(child);
                if (SkipDirs.Contains(name)) continue;
                try
                {
                    var attrs = File.GetAttributes(child);
                    if (attrs.HasFlag(FileAttributes.Hidden) || attrs.HasFlag(FileAttributes.System))
                        continue;
                }
                catch { continue; }
                stack.Push(child);
            }
        }
    }
}
