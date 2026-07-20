namespace WorkspaceVault.Core.Config;

public enum SourceMode
{
    Copy,
    Zip,
}

public sealed class SourceConfig
{
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public SourceMode Mode { get; set; } = SourceMode.Copy;
}
