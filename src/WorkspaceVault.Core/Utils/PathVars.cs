using System.Text.RegularExpressions;

namespace WorkspaceVault.Core.Utils;

/// <summary>Expands <c>${NAME}</c> environment-variable tokens in configuration
/// path values. Names are looked up as-is via
/// <see cref="Environment.GetEnvironmentVariable(string)"/>; unknown tokens are
/// left in place unchanged. No other transformation (no <c>~</c>, no
/// case-mapping, no OS translation) is performed — different operating systems
/// simply use their own variable names (<c>${USERPROFILE}</c> on Windows,
/// <c>${HOME}</c> on macOS/Linux, etc.).</summary>
public static class PathVars
{
    private static readonly Regex Token = new(@"\$\{([^}]+)\}", RegexOptions.Compiled);

    public static string Expand(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (!value.Contains("${")) return value;

        return Token.Replace(value, m =>
        {
            var v = Environment.GetEnvironmentVariable(m.Groups[1].Value);
            return v ?? m.Value;
        });
    }

    /// <summary>The <c>${NAME}</c> token that resolves to the current user's
    /// home directory on this operating system. Used when writing built-in
    /// default paths into <c>wv-config.yml</c>.</summary>
    public static string HomeToken { get; } =
        OperatingSystem.IsWindows() ? "${USERPROFILE}" : "${HOME}";
}
