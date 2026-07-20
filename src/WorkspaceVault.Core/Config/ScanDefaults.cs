namespace WorkspaceVault.Core.Config;

/// <summary>Built-in default paths for scan entry <c>output</c> fields.
/// Kept next to <see cref="ScansConfig"/> so both the VM layer and the config
/// loader materialise blanks with identical values.</summary>
public static class ScanDefaults
{
    public const string GitRepoFolder = "GitRepos";
    public const string ResilioSyncFolder = "ResilioSyncs";
    public const string PipFolder = "PipGlobal";
    public const string NpmFolder = "NpmGlobal";
    public const string MsStoreFolder = "MSStore";
    public const string WingetFolder = "Winget";
    public const string ScoopFolder = "Scoop";

    /// <summary>Resolved absolute default output <b>folder</b>. The final
    /// filename (<c>{entry.Name}.csv</c>) is appended by the VM at scan time,
    /// so renaming an entry never orphans its CSV.</summary>
    public static string OutputFolder(string subFolder)
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(docs, subFolder);
    }

    /// <summary>Env-var-based default output <b>folder</b>. Written into
    /// <c>wv-config.yml</c> so the on-disk value stays portable across users.
    /// The filename is derived from each entry's <c>name</c> at runtime.</summary>
    public static string OutputFolderTemplate(string subFolder)
        => $"{Utils.PathVars.HomeToken}/Documents/{subFolder}";

    /// <summary>Combine a (possibly env-var) folder with <c>{name}.csv</c>.</summary>
    public static string ResolveOutputFile(string? configuredFolder, string subFolder, string entryName)
    {
        var folder = string.IsNullOrWhiteSpace(configuredFolder)
            ? OutputFolder(subFolder)
            : Utils.PathVars.Expand(configuredFolder);
        return Path.Combine(folder, entryName + ".csv");
    }
}
