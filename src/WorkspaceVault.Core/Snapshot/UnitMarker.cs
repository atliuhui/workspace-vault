namespace WorkspaceVault.Core.Snapshot;

/// <summary>Which marker turned a directory into a unit. Order matches the
/// discovery precedence in the README: <c>.filekeep</c> wins over
/// <c>.gitignore</c>, which wins over a code-project template.</summary>
public enum UnitMarker
{
    FileKeep,
    GitIgnore,
    CodeTemplate,
}
