using System.IO.Compression;

namespace WorkspaceVault.Core.Snapshot;

/// <summary>Physically writes a unit's files to a destination folder in either
/// <c>copy</c> or <c>zip</c> mode. The returned string is the artifact path
/// that should appear in the manifest's <c>output</c> field (relative to the
/// unit-collection folder for the source, per README).</summary>
public static class SnapshotWriter
{
    /// <summary>Copy-mode: mirror <paramref name="unit"/>'s files into
    /// <paramref name="collectionRoot"/>/&lt;unit-relative-path&gt;/. Returns
    /// the relative directory (or empty for a root unit).</summary>
    public static string WriteCopy(DiscoveredUnit unit, IReadOnlyList<string> files, string collectionRoot)
    {
        var destDir = string.IsNullOrEmpty(unit.RelativePath)
            ? collectionRoot
            : Path.Combine(collectionRoot, unit.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(destDir);

        foreach (var rel in files)
        {
            var src = Path.Combine(unit.AbsolutePath, rel.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(src)) continue;
            var dst = Path.Combine(destDir, rel.Replace('/', Path.DirectorySeparatorChar));
            var dstDir = Path.GetDirectoryName(dst);
            if (!string.IsNullOrEmpty(dstDir)) Directory.CreateDirectory(dstDir);
            File.Copy(src, dst, overwrite: true);
        }

        return string.IsNullOrEmpty(unit.RelativePath) ? "." : unit.RelativePath;
    }

    /// <summary>Zip-mode: produce <paramref name="collectionRoot"/>/&lt;flat&gt;.yyyyMMdd.zip.
    /// Flattening: relative path with '/' replaced by '_'; a root unit uses
    /// <paramref name="sourceName"/>. Returns the zip's filename (no directory).</summary>
    public static string WriteZip(DiscoveredUnit unit, IReadOnlyList<string> files, string collectionRoot, string sourceName, DateTime timestamp)
    {
        Directory.CreateDirectory(collectionRoot);
        var stem = string.IsNullOrEmpty(unit.RelativePath)
            ? sourceName
            : unit.RelativePath.Replace('/', '_');
        var name = $"{stem}.{timestamp:yyyyMMdd}.zip";
        var zipPath = Path.Combine(collectionRoot, name);

        if (File.Exists(zipPath)) File.Delete(zipPath);

        using var fs = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write);
        using var archive = new ZipArchive(fs, ZipArchiveMode.Create);
        foreach (var rel in files)
        {
            var src = Path.Combine(unit.AbsolutePath, rel.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(src)) continue;
            archive.CreateEntryFromFile(src, rel, CompressionLevel.Optimal);
        }

        return name;
    }
}
