using System.Diagnostics;
using System.Text.Json;

namespace WorkspaceVault.Core.Scanners;

/// <summary>Runs <c>&lt;python&gt; -m pip list --format json --disable-pip-version-check</c>
/// and parses the JSON array of <c>{"name","version"}</c> objects.</summary>
public static class PipScanner
{
    /// <summary>Resolve the python executable per README §3.3:
    /// <paramref name="commandOverride"/> wins, else prefer <c>python</c> on PATH,
    /// else <c>python3</c>. Returns <c>null</c> when neither is available
    /// (caller should surface a friendly error).</summary>
    public static string? ResolveCommand(string? commandOverride)
    {
        if (!string.IsNullOrWhiteSpace(commandOverride))
            return ExeLookup.Resolve(commandOverride);
        return ExeLookup.Find("python") ?? ExeLookup.Find("python3");
    }

    public static IReadOnlyList<PipRecord> Scan(string? commandOverride)
    {
        var exe = ResolveCommand(commandOverride) ?? throw new InvalidOperationException(
            "No python executable found. Set 'command' in wv-config.yml or add python to PATH.");

        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("-m");
        psi.ArgumentList.Add("pip");
        psi.ArgumentList.Add("list");
        psi.ArgumentList.Add("--format");
        psi.ArgumentList.Add("json");
        psi.ArgumentList.Add("--disable-pip-version-check");

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException($"Failed to start '{exe}'.");
        var stdout = proc.StandardOutput.ReadToEnd();
        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"pip list failed (exit {proc.ExitCode}): {stderr.Trim()}");

        return ParseJson(stdout);
    }

    internal static IReadOnlyList<PipRecord> ParseJson(string json)
    {
        var results = new List<PipRecord>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return results;
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var name = item.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
            var version = item.TryGetProperty("version", out var v) ? v.GetString() ?? string.Empty : string.Empty;
            if (name.Length == 0) continue;
            results.Add(new PipRecord(name, version));
        }
        results.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return results;
    }
}
