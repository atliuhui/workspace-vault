namespace WorkspaceVault.Core.Clipboard;

/// <summary>
/// A single clipboard payload persisted on disk. The file itself is the source of truth;
/// this record is a lightweight view for the UI/store.
/// </summary>
public sealed record ClipItem(
    string FilePath,
    DateTime TimestampUtc,
    ClipKind Kind,
    long SizeBytes,
    bool IsPinned)
{
    public string FileName => Path.GetFileName(FilePath);
}
