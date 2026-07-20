namespace WorkspaceVault.Core.Scanners;

/// <summary>One row in a GitRepo scanner's CSV output.</summary>
public sealed record GitRepoRecord(
    string RelativePath,
    string RemoteUrl,
    string Branch,
    string CommitSha);
