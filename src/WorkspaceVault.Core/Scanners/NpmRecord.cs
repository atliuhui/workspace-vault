namespace WorkspaceVault.Core.Scanners;

/// <summary>One row emitted by the Npm scanner. Columns match README §3.4.</summary>
public sealed record NpmRecord(string Name, string Version);
