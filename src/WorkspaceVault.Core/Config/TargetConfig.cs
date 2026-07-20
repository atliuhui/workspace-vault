namespace WorkspaceVault.Core.Config;

/// <summary>
/// One backup destination. <see cref="Path"/> may contain <c>${NAME}</c> tokens
/// (expanded via <see cref="Utils.PathVars.Expand(string?)"/>) so the same config
/// can point at a home-relative folder on either Windows or Unix.
/// </summary>
public sealed class TargetConfig
{
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
}
