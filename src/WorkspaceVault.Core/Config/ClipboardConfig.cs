namespace WorkspaceVault.Core.Config;

public sealed class ClipboardConfig
{
    private const int DefaultMaxAutoSave = 100;

    /// <summary>Default paths written into <c>wv-config.yml</c>. Uses the
    /// current OS's home-directory env-var so the on-disk value stays honest
    /// about which platform produced it (see <see cref="Utils.PathVars"/>).</summary>
    public static string DefaultAutoSaveTemplate { get; } = $"{Utils.PathVars.HomeToken}/Documents/Clips/AutoSave";
    public static string DefaultFavoritesTemplate { get; } = $"{Utils.PathVars.HomeToken}/Documents/Clips/Favorites";

    public string? AutoSave { get; set; }
    public string? Favorites { get; set; }
    public int MaxAutoSave { get; set; } = DefaultMaxAutoSave;

    public string ResolveAutoSave() =>
        Utils.PathVars.Expand(string.IsNullOrWhiteSpace(AutoSave) ? DefaultAutoSaveTemplate : AutoSave);

    public string ResolveFavorites() =>
        Utils.PathVars.Expand(string.IsNullOrWhiteSpace(Favorites) ? DefaultFavoritesTemplate : Favorites);
}
