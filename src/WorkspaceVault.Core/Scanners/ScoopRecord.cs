namespace WorkspaceVault.Core.Scanners;

/// <summary>One row emitted by the Scoop scanner. Columns match README §3.7.
/// <paramref name="Bucket"/> is Scoop's <c>Source</c> field (e.g. <c>main</c>,
/// <c>extras</c>) — the bucket that supplied the manifest.</summary>
public sealed record ScoopRecord(string Name, string Version, string Bucket);
