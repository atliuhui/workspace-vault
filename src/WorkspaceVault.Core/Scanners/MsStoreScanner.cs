using System.Text.RegularExpressions;

namespace WorkspaceVault.Core.Scanners;

/// <summary>Runs <c>&lt;winget&gt; list --source msstore --accept-source-agreements</c>
/// and parses the fixed-width table. Uses <c>list</c> (not <c>export</c>) because
/// <c>export</c> omits the package name.
///
/// Rows are matched by locating the Microsoft Store product id token
/// (12–14 upper-case alphanumeric characters starting with <c>9</c> or <c>X</c>),
/// which is unambiguous even when the localized name contains spaces or CJK
/// characters that break naive column-index slicing.</summary>
public static class MsStoreScanner
{
    /// <summary>Product-id shape used by the Microsoft Store: starts with
    /// <c>9</c> or <c>X</c>, then 11–13 upper-case letters/digits (12–14 total).
    /// The trailing token in each row is the current version; an optional
    /// "Available" upgrade column is discarded.</summary>
    private static readonly Regex RowRegex = new(
        @"^(?<name>.+?)\s+(?<id>[9X][A-Z0-9]{11,13})\s+(?<version>\S+)(?:\s+\S+)?\s*$",
        RegexOptions.Compiled);

    public static string? ResolveCommand(string? commandOverride) => WingetCli.ResolveCommand(commandOverride);

    public static IReadOnlyList<MsStoreRecord> Scan(string? commandOverride)
    {
        var exe = ResolveCommand(commandOverride) ?? throw new InvalidOperationException(
            "winget not found. Set 'command' in wv-config.yml or add winget to PATH.");
        return ParseTable(WingetCli.RunList(exe, "msstore"));
    }

    internal static IReadOnlyList<MsStoreRecord> ParseTable(string output)
    {
        var results = new List<MsStoreRecord>();
        foreach (var line in WingetCli.Lines(output))
        {
            var m = RowRegex.Match(line);
            if (!m.Success) continue;

            var name = m.Groups["name"].Value.Trim();
            var id = m.Groups["id"].Value;
            var version = m.Groups["version"].Value;
            if (name.Equals("Name", StringComparison.OrdinalIgnoreCase)) continue;
            results.Add(new MsStoreRecord(id, name, version));
        }
        results.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return results;
    }
}
