using System.Diagnostics;
using System.Text.Json;

namespace WorkspaceVault.Core.Scanners;

/// <summary>Runs <c>&lt;npm&gt; ls -g --depth 0 --json</c> and parses the
/// <c>dependencies</c> object. Node global packages produce output like:
/// <c>{"dependencies":{"pkg":{"version":"1.2.3"}, ...}}</c>.</summary>
public static class NpmScanner
{
    /// <summary>Resolve the npm executable per README §3.4:
    /// <paramref name="commandOverride"/> wins, else <c>npm</c> on PATH (returning
    /// the full absolute path so shim <c>.cmd</c> files on Windows are picked up).
    /// Returns <c>null</c> when npm is not available.</summary>
    public static string? ResolveCommand(string? commandOverride)
    {
        if (!string.IsNullOrWhiteSpace(commandOverride))
            return ExeLookup.Resolve(commandOverride);
        return ExeLookup.Find("npm");
    }

    public static IReadOnlyList<NpmRecord> Scan(string? commandOverride)
    {
        var exe = ResolveCommand(commandOverride) ?? throw new InvalidOperationException(
            "npm not found. Set 'command' in wv-config.yml or add npm to PATH.");

        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("ls");
        psi.ArgumentList.Add("-g");
        psi.ArgumentList.Add("--depth");
        psi.ArgumentList.Add("0");
        psi.ArgumentList.Add("--json");

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException($"Failed to start '{exe}'.");
        var stdout = proc.StandardOutput.ReadToEnd();
        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        // npm returns non-zero even for successful listings when it detects
        // "extraneous" packages; the JSON is still valid. Only fail hard when
        // stdout is empty.
        if (string.IsNullOrWhiteSpace(stdout))
            throw new InvalidOperationException($"npm ls produced no output (exit {proc.ExitCode}): {stderr.Trim()}");

        return ParseJson(stdout);
    }

    internal static IReadOnlyList<NpmRecord> ParseJson(string json)
    {
        var results = new List<NpmRecord>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return results;
        if (!doc.RootElement.TryGetProperty("dependencies", out var deps)) return results;
        if (deps.ValueKind != JsonValueKind.Object) return results;

        foreach (var dep in deps.EnumerateObject())
        {
            var name = dep.Name;
            var version = string.Empty;
            if (dep.Value.ValueKind == JsonValueKind.Object
                && dep.Value.TryGetProperty("version", out var v)
                && v.ValueKind == JsonValueKind.String)
            {
                version = v.GetString() ?? string.Empty;
            }
            results.Add(new NpmRecord(name, version));
        }
        results.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return results;
    }
}
