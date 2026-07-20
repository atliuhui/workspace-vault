using System.Diagnostics;
using System.Text;

namespace WorkspaceVault.Core.Scanners;

/// <summary>Shared plumbing for the two scanners that shell out to
/// <c>winget list --source &lt;X&gt;</c> (msstore + winget). Keeps the
/// ProcessStartInfo, command resolution, and output line iteration in one
/// place so both scanners agree on encoding, argument order and spinner
/// handling.</summary>
internal static class WingetCli
{
    /// <summary>Resolve the winget executable: caller override wins, else
    /// <c>winget</c> on PATH. Returns <c>null</c> when winget is not
    /// available.</summary>
    public static string? ResolveCommand(string? commandOverride)
    {
        if (!string.IsNullOrWhiteSpace(commandOverride))
            return ExeLookup.Resolve(commandOverride);
        return ExeLookup.Find("winget");
    }

    /// <summary>Run <c>&lt;exe&gt; list --source &lt;source&gt;
    /// --accept-source-agreements</c> and return stdout. Throws when winget
    /// exits non-zero with no output at all.</summary>
    public static string RunList(string exe, string source)
    {
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add("list");
        psi.ArgumentList.Add("--source");
        psi.ArgumentList.Add(source);
        psi.ArgumentList.Add("--accept-source-agreements");

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException($"Failed to start '{exe}'.");
        var stdout = proc.StandardOutput.ReadToEnd();
        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        if (proc.ExitCode != 0 && string.IsNullOrWhiteSpace(stdout))
            throw new InvalidOperationException(
                $"winget list --source {source} failed (exit {proc.ExitCode}): {stderr.Trim()}");
        return stdout;
    }

    /// <summary>Iterate the meaningful lines from <c>winget list</c> output:
    /// split on <c>\r\n</c>/<c>\n</c>, drop the spinner overwrite prefix
    /// (chunk before an in-line <c>\r</c>), trim, skip blanks.</summary>
    public static IEnumerable<string> Lines(string output)
    {
        foreach (var raw in output.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
        {
            var line = raw.Split('\r').Last().TrimEnd();
            if (line.Length != 0) yield return line;
        }
    }
}
