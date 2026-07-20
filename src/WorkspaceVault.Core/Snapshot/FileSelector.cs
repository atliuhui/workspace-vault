using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.FileSystemGlobbing;
using WorkspaceVault.Core.FileKeep;

namespace WorkspaceVault.Core.Snapshot;

/// <summary>
/// Resolves the list of files that belong to a <see cref="DiscoveredUnit"/>.
/// The strategy depends on <see cref="DiscoveredUnit.Marker"/>:
/// <list type="bullet">
///   <item><see cref="UnitMarker.FileKeep"/> — evaluate rules in declaration order,
///     add-then-remove into a set.</item>
///   <item><see cref="UnitMarker.GitIgnore"/> — shell out to <c>git ls-files</c>.</item>
///   <item><see cref="UnitMarker.CodeTemplate"/> — enumerate everything and reject
///     files matched by the bundled template.</item>
/// </list>
/// All returned paths are unit-relative and use <c>/</c> as separator.
/// </summary>
public static class FileSelector
{
    public sealed record Selection(IReadOnlyList<string> Files, GitMetadata? Git);

    public sealed record GitMetadata(string? Remote, string? Branch, string? Commit);

    public static Selection Select(DiscoveredUnit unit)
    {
        return unit.Marker switch
        {
            UnitMarker.FileKeep => new Selection(SelectFileKeep(unit.AbsolutePath), null),
            UnitMarker.GitIgnore => SelectGit(unit.AbsolutePath),
            UnitMarker.CodeTemplate => new Selection(SelectTemplate(unit.AbsolutePath, unit.Template!), null),
            _ => new Selection(Array.Empty<string>(), null),
        };
    }

    // ------------------------------------------------------------------ FileKeep

    private static List<string> SelectFileKeep(string unitDir)
    {
        var rules = FileKeepDocument.Load(unitDir);
        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rule in rules)
        {
            var matched = MatchRule(unitDir, rule);
            if (rule.Include)
            {
                foreach (var m in matched) kept.Add(m);
            }
            else
            {
                foreach (var m in matched) kept.Remove(m);
            }
        }
        // Always include the marker itself so restore knows what a unit was.
        kept.Add(".filekeep");
        return kept.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static IEnumerable<string> MatchRule(string unitDir, FileKeepRule rule)
    {
        // Turn the rule's path into a Matcher pattern.
        string pattern = rule.Kind switch
        {
            FileKeepKind.File => rule.Path,
            FileKeepKind.Directory => rule.Path.TrimEnd('/') + "/**/*",
            FileKeepKind.Raw => rule.Path,
            _ => rule.Path,
        };

        var m = new Matcher(StringComparison.OrdinalIgnoreCase);
        m.AddInclude(pattern);
        var result = m.Execute(new Microsoft.Extensions.FileSystemGlobbing.Abstractions.DirectoryInfoWrapper(new DirectoryInfo(unitDir)));
        return result.Files.Select(f => f.Path.Replace('\\', '/'));
    }

    // ------------------------------------------------------------------ GitIgnore

    private static Selection SelectGit(string unitDir)
    {
        // Prefer authoritative git output; fall back to template-style filter if
        // git isn't on PATH or the directory isn't a repo.
        if (!TryRun("git", "ls-files -z --cached --others --exclude-standard", unitDir, out var stdout))
        {
            var fallback = SelectTemplate(unitDir, template: "csharp");
            return new Selection(fallback, null);
        }

        var files = stdout.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Replace('\\', '/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Also grab metadata for the manifest.
        var git = new GitMetadata(
            Remote: TryRun("git", "config --get remote.origin.url", unitDir, out var r) ? r.Trim() : null,
            Branch: TryRun("git", "rev-parse --abbrev-ref HEAD", unitDir, out var b) ? b.Trim() : null,
            Commit: TryRun("git", "rev-parse HEAD", unitDir, out var c) ? c.Trim() : null);

        return new Selection(files, git);
    }

    private static bool TryRun(string exe, string args, string cwd, out string stdout)
    {
        stdout = string.Empty;
        try
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                WorkingDirectory = cwd,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using var p = Process.Start(psi);
            if (p is null) return false;
            stdout = p.StandardOutput.ReadToEnd();
            p.WaitForExit(30_000);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    // ------------------------------------------------------------------ CodeTemplate

    private static List<string> SelectTemplate(string unitDir, string template)
    {
        var ignoreText = CodeTemplateRegistry.LoadTemplate(template);
        var patterns = ignoreText.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .ToList();

        var ig = new Ignore.Ignore();
        ig.Add(patterns);

        var kept = new List<string>();
        foreach (var full in Directory.EnumerateFiles(unitDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(unitDir, full).Replace('\\', '/');
            // Skip .git internals always.
            if (rel.StartsWith(".git/", StringComparison.OrdinalIgnoreCase)) continue;
            if (ig.IsIgnored(rel)) continue;
            kept.Add(rel);
        }
        kept.Sort(StringComparer.OrdinalIgnoreCase);
        return kept;
    }
}
