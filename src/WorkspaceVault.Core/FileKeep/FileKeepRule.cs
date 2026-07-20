namespace WorkspaceVault.Core.FileKeep;

public enum FileKeepKind
{
    File,       // "+ rel/path"        or "- rel/path"
    Directory,  // "+ rel/dir/**/*"    or "- rel/dir/**/*"
    Raw,        // any other glob pattern (kept verbatim, read-only from GUI perspective)
}

public sealed record FileKeepRule(bool Include, FileKeepKind Kind, string Path, string RawPattern)
{
    public override string ToString() => (Include ? "+ " : "- ") + RawPattern;
}
