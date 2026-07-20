using YamlDotNet.Serialization;

namespace WorkspaceVault.Core.Config;

/// <summary>Top-level `scans:` node in wv-config.yml.</summary>
public sealed class ScansConfig
{
    [YamlMember(Alias = "git_repo", ApplyNamingConventions = false)]
    public List<GitRepoScanEntry> GitRepo { get; set; } = new();

    [YamlMember(Alias = "resilio_sync", ApplyNamingConventions = false)]
    public List<ResilioSyncScanEntry> ResilioSync { get; set; } = new();

    public List<PipScanEntry> Pip { get; set; } = new();

    public List<NpmScanEntry> Npm { get; set; } = new();

    [YamlMember(Alias = "msstore", ApplyNamingConventions = false)]
    public List<MsStoreScanEntry> MsStore { get; set; } = new();

    public List<WingetScanEntry> Winget { get; set; } = new();

    public List<ScoopScanEntry> Scoop { get; set; } = new();
}

/// <summary>Single entry under <c>scans.git_repo</c>.</summary>
public sealed class GitRepoScanEntry
{
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string? Output { get; set; }
}

/// <summary>Single entry under <c>scans.resilio_sync</c>.</summary>
public sealed class ResilioSyncScanEntry
{
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string? Output { get; set; }
}

/// <summary>Single entry under <c>scans.pip</c>. `command` is optional — falls back
/// to <c>python</c> then <c>python3</c> on PATH.</summary>
public sealed class PipScanEntry
{
    public string Name { get; set; } = string.Empty;
    public string? Command { get; set; }
    public string? Output { get; set; }
}

/// <summary>Single entry under <c>scans.npm</c>. `command` is optional — falls back
/// to <c>npm</c> on PATH.</summary>
public sealed class NpmScanEntry
{
    public string Name { get; set; } = string.Empty;
    public string? Command { get; set; }
    public string? Output { get; set; }
}

/// <summary>Single entry under <c>scans.msstore</c>. `command` is optional — falls back
/// to <c>winget</c> on PATH.</summary>
public sealed class MsStoreScanEntry
{
    public string Name { get; set; } = string.Empty;
    public string? Command { get; set; }
    public string? Output { get; set; }
}

/// <summary>Single entry under <c>scans.winget</c>. `command` is optional — falls back
/// to <c>winget</c> on PATH.</summary>
public sealed class WingetScanEntry
{
    public string Name { get; set; } = string.Empty;
    public string? Command { get; set; }
    public string? Output { get; set; }
}

/// <summary>Single entry under <c>scans.scoop</c>. `command` is optional — falls back
/// to <c>scoop</c> on PATH.</summary>
public sealed class ScoopScanEntry
{
    public string Name { get; set; } = string.Empty;
    public string? Command { get; set; }
    public string? Output { get; set; }
}
