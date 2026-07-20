using Spectre.Console;
using WorkspaceVault.Core.Config;
using WorkspaceVault.Core.Snapshot;
using WorkspaceVault.Core.Utils;

namespace WorkspaceVault.Cli;

/// <summary>
/// Command-line entry point for <c>wv</c>. Hand-rolled arg parsing keeps the
/// binary small and avoids churn from pre-release <c>System.CommandLine</c> APIs.
/// </summary>
internal static class CliEntry
{
    public static int Run(string[] args)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            PrintUsage();
            return args.Length == 0 ? 1 : 0;
        }

        var command = args[0];
        var rest = args.Skip(1).ToArray();

        try
        {
            return command switch
            {
                "snapshot" => RunSnapshot(rest, previewOnly: false),
                "preview" => RunSnapshot(rest, previewOnly: true),
                _ => Unknown(command),
            };
        }
        catch (ArgumentException aex)
        {
            AnsiConsole.MarkupLineInterpolated($"[red]error:[/] {aex.Message}");
            return 2;
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLineInterpolated($"[red]error:[/] {ex.Message}");
            return 1;
        }
    }

    // ------------------------------------------------------------------ commands

    private static int RunSnapshot(string[] args, bool previewOnly)
    {
        var opts = ParseSnapshotArgs(args);

        // Build the (source, target) plan.
        List<(SourceConfig Src, TargetConfig Tgt, SourceMode Mode, bool AdHoc)> plan;

        if (!string.IsNullOrEmpty(opts.SourcePath))
        {
            // Ad-hoc: single source, single target (either --target as a path, or
            // fall back to the current directory).
            var src = new SourceConfig
            {
                Name = Path.GetFileName(opts.SourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) ?? "source",
                Path = opts.SourcePath,
                Mode = opts.Mode ?? SourceMode.Copy,
            };
            if (string.IsNullOrEmpty(opts.Target))
                throw new ArgumentException("--target is required in --source mode.");

            var tgt = new TargetConfig { Name = "adhoc", Path = opts.Target };
            plan = new() { (src, tgt, src.Mode, /* adHoc */ true) };
        }
        else
        {
            // Config-driven.
            var configPath = opts.ConfigPath ?? WvConfigLoader.DefaultPath;
            var config = WvConfigLoader.LoadOrDefault(configPath);
            if (config.Sources.Count == 0)
                throw new ArgumentException($"No sources defined in {configPath}.");
            if (config.Targets.Count == 0)
                throw new ArgumentException($"No targets defined in {configPath}. Add a 'targets:' block or pass --source + --target.");

            // Filter targets by name if requested.
            var targets = string.IsNullOrEmpty(opts.Target)
                ? config.Targets
                : config.Targets.Where(t => string.Equals(t.Name, opts.Target, StringComparison.OrdinalIgnoreCase)).ToList();
            if (targets.Count == 0)
                throw new ArgumentException($"No target named '{opts.Target}' in {configPath}.");

            plan = (from s in config.Sources
                    from t in targets
                    select (s, t, opts.Mode ?? s.Mode, /* adHoc */ false)).ToList();
        }

        AnsiConsole.MarkupLine(previewOnly
            ? "[yellow]preview[/] mode — writing manifests only, no artifacts."
            : "[green]snapshot[/] mode — writing artifacts + manifests.");

        var summary = new Table().Border(TableBorder.Rounded);
        summary.AddColumns("Source", "Target", "Mode", "Units", "Files", "Manifest");

        foreach (var (src, tgt, mode, adHoc) in plan)
        {
            var runOpts = new SnapshotRunner.RunOptions(src, tgt, mode, previewOnly, adHoc);
            AnsiConsole.MarkupLineInterpolated($"[bold]-> {src.Name}[/] -> [bold]{tgt.Name}[/] ({mode}) at [dim]{PathVars.Expand(tgt.Path)}[/]");

            SnapshotRunner.RunResult result = default!;
            AnsiConsole.Progress()
                .Columns(new ProgressColumn[]
                {
                    // Fixed-width columns first (spinner, bar, percent) so the
                    // variable description on the right can grow and shrink
                    // without shifting anything on its left.
                    new SpinnerColumn(),
                    new ProgressBarColumn(),
                    new PercentageColumn(),
                    new TaskDescriptionColumn { Alignment = Justify.Left },
                })
                .Start(ctx =>
                {
                    var task = ctx.AddTask($"[green]{src.Name}[/]");
                    result = SnapshotRunner.Run(runOpts, u =>
                    {
                        if (task.MaxValue != u.Total)
                            task.MaxValue = u.Total;
                        task.Value = u.Index;
                        task.Description = $"[green]{src.Name}[/] [dim]{u.Unit.RelativePath}[/] ({u.FileCount} files)";
                    });
                    task.Value = task.MaxValue;
                });

            var fileTotal = result.Units.Sum(u => u.FileCount);
            summary.AddRow(
                Markup.Escape(src.Name),
                Markup.Escape(tgt.Name),
                mode.ToString(),
                result.Units.Count.ToString(),
                fileTotal.ToString(),
                Markup.Escape(result.ManifestPath));
        }

        AnsiConsole.Write(summary);
        return 0;
    }

    // ------------------------------------------------------------------ arg parsing

    private sealed class SnapshotArgs
    {
        public string? SourcePath;
        public string? ConfigPath;
        public string? Target;      // may be a path (--source mode) or a name (config mode)
        public SourceMode? Mode;    // when omitted, per-source mode from config wins.
    }

    private static SnapshotArgs ParseSnapshotArgs(string[] args)
    {
        var o = new SnapshotArgs();
        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            switch (a)
            {
                case "--source":
                    o.SourcePath = RequireValue(args, ref i, a);
                    break;
                case "--config":
                    o.ConfigPath = RequireValue(args, ref i, a);
                    break;
                case "--target":
                    o.Target = RequireValue(args, ref i, a);
                    break;
                case "--mode":
                    var mv = RequireValue(args, ref i, a);
                    if (!Enum.TryParse<SourceMode>(mv, ignoreCase: true, out var mode))
                        throw new ArgumentException($"Invalid --mode '{mv}'. Expected 'copy' or 'zip'.");
                    o.Mode = mode;
                    break;
                default:
                    throw new ArgumentException($"Unknown option '{a}'.");
            }
        }

        if (!string.IsNullOrEmpty(o.SourcePath) && !string.IsNullOrEmpty(o.ConfigPath))
            throw new ArgumentException("--source and --config are mutually exclusive.");
        return o;
    }

    private static string RequireValue(string[] args, ref int i, string flag)
    {
        if (i + 1 >= args.Length)
            throw new ArgumentException($"{flag} requires a value.");
        return args[++i];
    }

    // ------------------------------------------------------------------ misc

    private static bool IsHelp(string s) => s is "-h" or "--help" or "help";

    private static int Unknown(string command)
    {
        AnsiConsole.MarkupLineInterpolated($"[red]unknown command:[/] {command}");
        PrintUsage();
        return 2;
    }

    private static void PrintUsage()
    {
        AnsiConsole.MarkupLine("[bold]wv[/] — Workspace Vault backup CLI");
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[bold]Usage:[/]");
        AnsiConsole.WriteLine("  wv snapshot --source <dir> [--mode copy|zip] --target <path>");
        AnsiConsole.WriteLine("  wv snapshot [--config <file>] [--target <name>]");
        AnsiConsole.WriteLine("  wv preview  [--config <file>] [--target <name>]");
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[bold]Options:[/]");
        AnsiConsole.WriteLine("  --source <dir>     Ad-hoc single-source run; requires --target as a path.");
        AnsiConsole.WriteLine("  --config <file>    YAML config file; defaults to ~/wv-config.yml.");
        AnsiConsole.WriteLine("  --target <val>     Target path (with --source) or target name (config mode).");
        AnsiConsole.WriteLine("  --mode copy|zip    Override source mode.");
        AnsiConsole.WriteLine("  -h, --help         Show this help.");
    }
}
