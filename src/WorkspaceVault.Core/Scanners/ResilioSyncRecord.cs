namespace WorkspaceVault.Core.Scanners;

/// <summary>One row in a ResilioSync scanner's CSV output.</summary>
public sealed record ResilioSyncRecord(
    string RelativePath,
    string FolderId,
    string FolderType,
    string Owner);
