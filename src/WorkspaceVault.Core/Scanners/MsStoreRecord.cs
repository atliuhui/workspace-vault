namespace WorkspaceVault.Core.Scanners;

/// <summary>One row emitted by the MSStore scanner. Columns match README §3.5.</summary>
public sealed record MsStoreRecord(string Id, string Name, string Version);
