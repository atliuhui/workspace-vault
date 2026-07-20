using System.Text.RegularExpressions;

namespace WorkspaceVault.Core.Scanners;

/// <summary>Runs <c>&lt;winget&gt; list --source winget --accept-source-agreements</c>
/// and parses the fixed-width table. Uses <c>list</c> (not <c>export</c>) because
/// <c>export</c> omits the package name.
///
/// Rows are matched by locating a winget package identifier token. Every entry
/// in the winget source uses a hierarchical id like <c>Microsoft.WindowsTerminal</c>
/// or <c>7zip.7zip</c> — always contains at least one <c>.</c>, no spaces, and
/// alphanumeric-plus-<c>._+-</c> characters. That anchor lets us cope with
/// CJK-containing Name columns that would otherwise break naive column-index
/// slicing (winget pads for display width, not string index).</summary>
public static class WingetScanner
{
    /// <summary>Row shape: <c>Name  Id  Version [Available]</c>. Id must contain
    /// at least one dot and no whitespace; a name/id boundary needs 2+ spaces so
    /// we don't mistake dots inside the name for the id (e.g. version-in-name
    /// like "LINQPad 5 version 5.52.1").</summary>
    private static readonly Regex RowRegex = new(
        @"^(?<name>.+?)\s{2,}(?<id>[A-Za-z0-9][A-Za-z0-9._+\-]*\.[A-Za-z0-9._+\-]+)\s{2,}(?<version>>\s\S+|\S+)(?:\s{2,}\S+)?\s*$",
        RegexOptions.Compiled);

    public static string? ResolveCommand(string? commandOverride) => WingetCli.ResolveCommand(commandOverride);

    public static IReadOnlyList<WingetRecord> Scan(string? commandOverride)
    {
        var exe = ResolveCommand(commandOverride) ?? throw new InvalidOperationException(
            "winget not found. Set 'command' in wv-config.yml or add winget to PATH.");

        var wingetSourceRows = ParseTable(WingetCli.RunList(exe, "winget"));

        // The same MS Store app shows up under both `--source winget` (with a
        // Publisher.Product id) and `--source msstore` (with a MSIX product id).
        // The MSStore scanner is the canonical view for those, so drop any
        // winget-source row whose display name also appears in the msstore
        // source to avoid double-counting across the two scanners.
        var msstoreNames = new HashSet<string>(
            MsStoreScanner.ParseTable(WingetCli.RunList(exe, "msstore"))
                .Select(r => r.Name),
            StringComparer.OrdinalIgnoreCase);

        if (msstoreNames.Count == 0) return wingetSourceRows;
        return wingetSourceRows.Where(r => !msstoreNames.Contains(r.Name)).ToList();
    }

    internal static IReadOnlyList<WingetRecord> ParseTable(string output)
    {
        var results = new List<WingetRecord>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in WingetCli.Lines(output))
        {
            var m = RowRegex.Match(line);
            if (!m.Success) continue;

            var name = m.Groups["name"].Value.Trim();
            var id = m.Groups["id"].Value;
            var version = m.Groups["version"].Value.Trim();
            if (name.Equals("Name", StringComparison.OrdinalIgnoreCase)) continue;
            // Dedupe — winget occasionally lists the same id twice (e.g. per-arch
            // native runtime packages that share a display name).
            if (!seen.Add(id)) continue;
            results.Add(new WingetRecord(id, name, version));
        }
        results.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return results;
    }
}
