using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace WorkspaceVault.Core.Scanners;

/// <summary>Runs <c>&lt;scoop&gt; export</c> and parses the JSON output into a
/// list of installed apps. Unlike winget, scoop emits full structured JSON with
/// <c>Name</c>, <c>Version</c>, and <c>Source</c> (bucket) fields — no fixed-width
/// table parsing needed.</summary>
public static class ScoopScanner
{
    /// <summary>Resolve the scoop executable per README §3.7:
    /// <paramref name="commandOverride"/> wins, else <c>scoop</c> on PATH
    /// (typically <c>~/scoop/shims/scoop.cmd</c>). Returns <c>null</c> when scoop
    /// is not available.</summary>
    public static string? ResolveCommand(string? commandOverride)
    {
        if (!string.IsNullOrWhiteSpace(commandOverride))
            return ExeLookup.Resolve(commandOverride);
        return ExeLookup.Find("scoop");
    }

    public static IReadOnlyList<ScoopRecord> Scan(string? commandOverride)
    {
        var exe = ResolveCommand(commandOverride) ?? throw new InvalidOperationException(
            "scoop not found. Set 'command' in wv-config.yml or add scoop to PATH.");

        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add("export");

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException($"Failed to start '{exe}'.");
        var stdout = proc.StandardOutput.ReadToEnd();
        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        if (proc.ExitCode != 0 && string.IsNullOrWhiteSpace(stdout))
            throw new InvalidOperationException($"scoop export failed (exit {proc.ExitCode}): {stderr.Trim()}");

        return ParseJson(stdout);
    }

    internal static IReadOnlyList<ScoopRecord> ParseJson(string json)
    {
        var results = new List<ScoopRecord>();
        if (string.IsNullOrWhiteSpace(json)) return results;

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("apps", out var apps) ||
            apps.ValueKind != JsonValueKind.Array)
            return results;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in apps.EnumerateArray())
        {
            var name = TryGet(app, "Name");
            var version = TryGet(app, "Version");
            var bucket = TryGet(app, "Source");
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (!seen.Add(name)) continue;
            results.Add(new ScoopRecord(name, version, bucket));
        }
        results.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return results;
    }

    private static string TryGet(JsonElement obj, string name)
    {
        // Property names in scoop export are TitleCase (Name/Version/Source),
        // but be tolerant in case a wrapper renames them.
        foreach (var p in obj.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                return p.Value.ValueKind == JsonValueKind.String ? (p.Value.GetString() ?? "") : p.Value.ToString();
        return string.Empty;
    }
}
