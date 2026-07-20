namespace WorkspaceVault.Core.Scanners;

/// <summary>PATH lookup used by command-based scanners. Returns the full path
/// (including <c>.cmd/.bat</c> on Windows) so <see cref="System.Diagnostics.Process"/>
/// can start Node shim scripts.</summary>
internal static class ExeLookup
{
    /// <summary>Find <paramref name="command"/> on PATH. On Windows, tries each
    /// entry in PATHEXT (.EXE, .CMD, .BAT, …). Returns the absolute path, or
    /// <c>null</c> if not found.</summary>
    public static string? Find(string command)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var exts = OperatingSystem.IsWindows()
            ? (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.CMD;.BAT").Split(';')
            : new[] { string.Empty };
        foreach (var dir in pathEnv.Split(Path.PathSeparator))
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            foreach (var ext in exts)
            {
                var candidate = Path.Combine(dir, command + ext);
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    /// <summary>Resolve a user-supplied command value to a launchable path.
    /// Rules:
    /// <list type="bullet">
    /// <item>Values containing a directory separator → used as-is (the caller
    /// pointed at a specific file on disk).</item>
    /// <item>Bare names (e.g. <c>npm</c>, <c>python</c>) → looked up on PATH via
    /// <see cref="Find"/> so Windows <c>.cmd</c>/<c>.bat</c> shims (npm, yarn, …)
    /// resolve to their full path — matching how the field behaves when left
    /// blank.</item>
    /// </list>
    /// Returns <c>null</c> when a bare name cannot be located.</summary>
    public static string? Resolve(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        command = Utils.PathVars.Expand(command);
        if (command.IndexOfAny(new[] { '/', '\\' }) >= 0)
            return command;
        return Find(command);
    }
}
