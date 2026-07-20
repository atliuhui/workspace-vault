namespace WorkspaceVault.Core.Snapshot;

/// <summary>A directory identified as a unit by <see cref="UnitDiscovery"/>.</summary>
/// <param name="AbsolutePath">Full path to the unit directory on disk.</param>
/// <param name="RelativePath">Path relative to the enclosing source root. Empty when
/// the unit is the source root itself. Uses <c>/</c> as separator.</param>
/// <param name="Marker">Which marker turned this directory into a unit.</param>
/// <param name="Template">The bundled <c>.gitignore</c> template used when
/// <see cref="Marker"/> is <see cref="UnitMarker.CodeTemplate"/>; otherwise null.</param>
public sealed record DiscoveredUnit(
    string AbsolutePath,
    string RelativePath,
    UnitMarker Marker,
    string? Template);
