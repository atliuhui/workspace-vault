namespace WorkspaceVault.Core.Scanners;

/// <summary>One row emitted by the Pip scanner. Columns match README §3.3.</summary>
public sealed record PipRecord(string Name, string Version);
