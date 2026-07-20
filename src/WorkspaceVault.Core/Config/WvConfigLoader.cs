using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace WorkspaceVault.Core.Config;

public static class WvConfigLoader
{
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "wv-config.yml");

    public static WvConfig LoadOrDefault(string? path = null)
    {
        var file = path ?? DefaultPath;
        if (!File.Exists(file))
            return new WvConfig();

        var text = File.ReadAllText(file);
        if (string.IsNullOrWhiteSpace(text))
            return new WvConfig();

        var deserializer = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .IgnoreUnmatchedProperties()
            .Build();

        return deserializer.Deserialize<WvConfig>(text) ?? new WvConfig();
    }

    /// <summary>Serialises <paramref name="config"/> back to <paramref name="path"/> (or <see cref="DefaultPath"/>).
    /// Blank fields with well-known built-in defaults (clipboard paths, scan
    /// output paths) are materialised to their resolved absolute paths so the
    /// on-disk YAML shows the concrete location the app will actually use.</summary>
    /// <summary>Writes <paramref name="config"/> back to <paramref name="path"/>
    /// (defaults to <see cref="DefaultPath"/>). Fills in any blank
    /// clipboard/output fields with the standard defaults so the on-disk file
    /// stays self-describing after every save.</summary>
    public static void Save(WvConfig config, string? path = null)
    {
        var file = path ?? DefaultPath;
        MaterializeDefaults(config);

        var dir = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var serializer = new SerializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .Build();
        var body = serializer.Serialize(config);
        File.WriteAllText(file, "# Workspace Vault configuration. Edited by the app; comments are not preserved.\n" + body);
    }

    private static void MaterializeDefaults(WvConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.Clipboard.AutoSave))
            config.Clipboard.AutoSave = ClipboardConfig.DefaultAutoSaveTemplate;
        if (string.IsNullOrWhiteSpace(config.Clipboard.Favorites))
            config.Clipboard.Favorites = ClipboardConfig.DefaultFavoritesTemplate;

        foreach (var e in config.Scans.GitRepo)
            e.Output = FillOutput(e.Output, ScanDefaults.GitRepoFolder, e.Name);
        foreach (var e in config.Scans.ResilioSync)
            e.Output = FillOutput(e.Output, ScanDefaults.ResilioSyncFolder, e.Name);
        foreach (var e in config.Scans.Pip)
            e.Output = FillOutput(e.Output, ScanDefaults.PipFolder, e.Name);
        foreach (var e in config.Scans.Npm)
            e.Output = FillOutput(e.Output, ScanDefaults.NpmFolder, e.Name);
        foreach (var e in config.Scans.MsStore)
            e.Output = FillOutput(e.Output, ScanDefaults.MsStoreFolder, e.Name);
        foreach (var e in config.Scans.Winget)
            e.Output = FillOutput(e.Output, ScanDefaults.WingetFolder, e.Name);
        foreach (var e in config.Scans.Scoop)
            e.Output = FillOutput(e.Output, ScanDefaults.ScoopFolder, e.Name);
    }

    private static string FillOutput(string? current, string subFolder, string entryName)
    {
        if (!string.IsNullOrWhiteSpace(current)) return current!;
        return ScanDefaults.OutputFolderTemplate(subFolder);
    }

    /// <summary>
    /// Writes a commented starter <c>wv-config.yml</c> at <see cref="DefaultPath"/> if it
    /// doesn't already exist. Returns <c>true</c> when a new file was created.
    /// </summary>
    public static bool EnsureDefaultExists(string? path = null)
    {
        var file = path ?? DefaultPath;
        if (File.Exists(file)) return false;
        try
        {
            var dir = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(file, DefaultTemplate);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private const string DefaultTemplate = """
        # Workspace Vault configuration.
        # See README for the full concept model. A source is a directory tree; a unit
        # is a subdirectory whose .filekeep governs which files back up.

        targets: []
        # targets:
        #   - name: NAS
        #     path: \\NAS\WVBackup

        sources: []
        # sources:
        #   - name: Projects
        #     path: C:\Users\me\Projects
        #     mode: Copy     # Copy | Zip

        clipboard:
          # Leave paths empty to use the platform default (under Documents/Clips).
          autoSave:
          favorites:
          maxAutoSave: 100
        """;
}
