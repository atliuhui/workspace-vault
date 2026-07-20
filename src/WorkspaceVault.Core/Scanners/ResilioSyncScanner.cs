using System.Text;

namespace WorkspaceVault.Core.Scanners;

/// <summary>
/// Recursively finds Resilio Sync shared folders (directories that contain a
/// <c>.sync/ID</c> file) below a root directory and produces one row per
/// share.
/// </summary>
public static class ResilioSyncScanner
{
    public static IReadOnlyList<ResilioSyncRecord> Scan(string rootPath)
    {
        var results = new List<ResilioSyncRecord>();
        rootPath = Utils.PathVars.Expand(rootPath);
        if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
            return results;

        Walk(new DirectoryInfo(rootPath), rootPath, results);
        results.Sort((a, b) => string.CompareOrdinal(a.RelativePath, b.RelativePath));
        return results;
    }

    private static void Walk(DirectoryInfo dir, string root, List<ResilioSyncRecord> sink)
    {
        var idFile = Path.Combine(dir.FullName, ".sync", "ID");
        if (File.Exists(idFile))
        {
            sink.Add(BuildRecord(root, dir.FullName));
            // Resilio Sync doesn't nest shares, so we stop descending here.
            return;
        }

        DirectoryInfo[] children;
        try { children = dir.GetDirectories(); }
        catch { return; }

        foreach (var child in children)
        {
            if ((child.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            if (child.Name is ".sync") continue;
            Walk(child, root, sink);
        }
    }

    private static ResilioSyncRecord BuildRecord(string root, string folderPath)
    {
        var rel = Path.GetRelativePath(root, folderPath).Replace('\\', '/');
        var syncDir = Path.Combine(folderPath, ".sync");
        var folderId = TryReadFolderId(Path.Combine(syncDir, "ID"));
        var (folderType, owner) = TryReadFolderType(Path.Combine(syncDir, "FolderType"));
        return new ResilioSyncRecord(rel, folderId, folderType, owner);
    }

    private static string TryReadFolderId(string path)
    {
        try
        {
            var raw = File.ReadAllBytes(path);
            // Hex-encode raw bytes to a lowercase string (per README spec).
            var sb = new StringBuilder(raw.Length * 2);
            foreach (var b in raw) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
        catch { return string.Empty; }
    }

    private static (string type, string owner) TryReadFolderType(string path)
    {
        if (!File.Exists(path)) return (string.Empty, string.Empty);
        try
        {
            var bytes = File.ReadAllBytes(path);
            var dict = BencodeReader.TryReadDict(bytes);
            if (dict is null) return (string.Empty, string.Empty);

            var type = dict.TryGetValue("type", out var t) && t is long l
                ? l.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : string.Empty;
            var owner = dict.TryGetValue("owner", out var o) && o is string s
                ? s
                : string.Empty;
            return (type, owner);
        }
        catch { return (string.Empty, string.Empty); }
    }
}
