namespace WorkspaceVault.Core.Scanners;

/// <summary>One row emitted by the Winget scanner. Columns match README §3.6.</summary>
public sealed record WingetRecord(string Id, string Name, string Version);
