using System.Globalization;
using WorkspaceVault.Core.Config;

namespace WorkspaceVault.Core.Clipboard;

public sealed class ClipStore
{
    private readonly ClipboardConfig _config;

    public ClipStore(ClipboardConfig config)
    {
        _config = config;
        AutoSavePath = config.ResolveAutoSave();
        FavoritesPath = config.ResolveFavorites();
        Directory.CreateDirectory(AutoSavePath);
        Directory.CreateDirectory(FavoritesPath);
    }

    public string AutoSavePath { get; }
    public string FavoritesPath { get; }
    public int MaxAutoSave => _config.MaxAutoSave;

    public IReadOnlyList<ClipItem> Enumerate()
    {
        var list = new List<ClipItem>();
        list.AddRange(ReadFolder(AutoSavePath, pinned: false));
        list.AddRange(ReadFolder(FavoritesPath, pinned: true));
        list.Sort(static (a, b) => string.CompareOrdinal(b.FileName, a.FileName));
        return list;
    }

    public ClipItem Save(byte[] payload, ClipKind kind, DateTime timestampUtc)
    {
        var name = FormatFileName(timestampUtc, kind);
        var full = Path.Combine(AutoSavePath, name);
        File.WriteAllBytes(full, payload);
        return new ClipItem(full, timestampUtc, kind, payload.LongLength, IsPinned: false);
    }

    public ClipItem Pin(ClipItem item)
    {
        if (item.IsPinned) return item;
        var target = Path.Combine(FavoritesPath, item.FileName);
        File.Move(item.FilePath, target, overwrite: true);
        return item with { FilePath = target, IsPinned = true };
    }

    public ClipItem Unpin(ClipItem item)
    {
        if (!item.IsPinned) return item;
        var target = Path.Combine(AutoSavePath, item.FileName);
        File.Move(item.FilePath, target, overwrite: true);
        return item with { FilePath = target, IsPinned = false };
    }

    public void Delete(ClipItem item)
    {
        if (File.Exists(item.FilePath))
            File.Delete(item.FilePath);
    }

    /// <summary>Enforce MaxAutoSave: delete oldest files in AutoSave/ beyond the cap.</summary>
    public int PruneAutoSave()
    {
        if (MaxAutoSave <= 0) return 0;
        var files = new DirectoryInfo(AutoSavePath)
            .EnumerateFiles()
            .Where(f => ClipKindExtensions.FromExtension(f.Extension) != ClipKind.Unknown)
            .OrderBy(f => f.Name, StringComparer.Ordinal)
            .ToList();
        var excess = files.Count - MaxAutoSave;
        if (excess <= 0) return 0;
        var deleted = 0;
        foreach (var f in files.Take(excess))
        {
            try { f.Delete(); deleted++; }
            catch { /* best-effort */ }
        }
        return deleted;
    }

    private static IEnumerable<ClipItem> ReadFolder(string dir, bool pinned)
    {
        if (!Directory.Exists(dir)) yield break;
        foreach (var file in new DirectoryInfo(dir).EnumerateFiles())
        {
            var kind = ClipKindExtensions.FromExtension(file.Extension);
            if (kind == ClipKind.Unknown) continue;
            var ts = TryParseTimestamp(Path.GetFileNameWithoutExtension(file.Name))
                     ?? file.CreationTimeUtc;
            yield return new ClipItem(file.FullName, ts, kind, file.Length, pinned);
        }
    }

    private static string FormatFileName(DateTime tsUtc, ClipKind kind)
    {
        var stamp = tsUtc.ToString("yyyy-MM-ddTHH-mm-ss-fff", CultureInfo.InvariantCulture);
        return stamp + kind.Extension();
    }

    private static DateTime? TryParseTimestamp(string stem)
    {
        return DateTime.TryParseExact(
            stem, "yyyy-MM-ddTHH-mm-ss-fff",
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var dt) ? dt : null;
    }
}
