namespace WorkspaceVault.Core.Config;

/// <summary>
/// Root of wv-config.yml. Only the sections we consume are typed;
/// unknown top-level keys are ignored by the loader.
/// </summary>
public sealed class WvConfig
{
    public List<TargetConfig> Targets { get; set; } = new();
    public List<SourceConfig> Sources { get; set; } = new();
    public ClipboardConfig Clipboard { get; set; } = new();
    public ScansConfig Scans { get; set; } = new();
}
