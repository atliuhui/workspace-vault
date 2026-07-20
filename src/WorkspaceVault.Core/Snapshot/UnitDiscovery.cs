namespace WorkspaceVault.Core.Snapshot;

/// <summary>
/// Walks a source directory tree looking for "units": directories that carry a
/// <c>.filekeep</c> (highest priority), a <c>.gitignore</c>, or a code-project
/// marker file. Once a unit is identified we stop descending into it so nested
/// projects don't get double-snapshotted.
/// </summary>
public static class UnitDiscovery
{
    /// <summary>Discover units under <paramref name="sourceRoot"/>. The root itself
    /// is considered as a candidate too.</summary>
    public static IReadOnlyList<DiscoveredUnit> Discover(string sourceRoot)
    {
        if (!Directory.Exists(sourceRoot))
            return Array.Empty<DiscoveredUnit>();

        var results = new List<DiscoveredUnit>();
        Walk(sourceRoot, sourceRoot, results);
        return results;
    }

    private static void Walk(string sourceRoot, string current, List<DiscoveredUnit> sink)
    {
        var marker = ClassifyDirectory(current, out var template);
        if (marker.HasValue)
        {
            var rel = RelativeOf(sourceRoot, current);
            sink.Add(new DiscoveredUnit(current, rel, marker.Value, template));
            return; // stop descending: units are opaque.
        }

        IEnumerable<string> subs;
        try
        {
            subs = Directory.EnumerateDirectories(current);
        }
        catch (UnauthorizedAccessException) { return; }
        catch (IOException) { return; }

        foreach (var sub in subs)
        {
            var name = Path.GetFileName(sub);
            // Common noise directories we should never descend into.
            if (name is null) continue;
            if (name.Equals(".git", StringComparison.OrdinalIgnoreCase)) continue;
            Walk(sourceRoot, sub, sink);
        }
    }

    private static UnitMarker? ClassifyDirectory(string dir, out string? template)
    {
        template = null;
        if (File.Exists(Path.Combine(dir, ".filekeep")))
            return UnitMarker.FileKeep;
        if (File.Exists(Path.Combine(dir, ".gitignore")))
            return UnitMarker.GitIgnore;
        var t = CodeTemplateRegistry.DetectTemplate(dir);
        if (t is not null)
        {
            template = t;
            return UnitMarker.CodeTemplate;
        }
        return null;
    }

    private static string RelativeOf(string root, string path)
    {
        var rel = Path.GetRelativePath(root, path);
        if (rel == ".") return string.Empty;
        return rel.Replace('\\', '/');
    }
}
