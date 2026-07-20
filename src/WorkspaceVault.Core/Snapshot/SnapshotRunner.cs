using WorkspaceVault.Core.Config;
using WorkspaceVault.Core.Utils;

namespace WorkspaceVault.Core.Snapshot;

/// <summary>Orchestrates a snapshot / preview run for a single (source, target)
/// pair. Callers pass in an optional progress callback so a CLI or GUI can
/// render per-unit status without depending on any UI framework here.</summary>
public static class SnapshotRunner
{
    public sealed record RunOptions(
        SourceConfig Source,
        TargetConfig Target,
        SourceMode Mode,
        bool PreviewOnly,
        // Ad-hoc runs skip the extra <source.name>/ folder under the target.
        bool AdHoc);

    public sealed record UnitProgress(int Index, int Total, DiscoveredUnit Unit, int FileCount, string? Output);

    public sealed record RunResult(string ManifestPath, IReadOnlyList<UnitProgress> Units);

    public static RunResult Run(RunOptions opts, Action<UnitProgress>? onUnit = null)
    {
        var sourcePath = PathVars.Expand(opts.Source.Path);
        var targetPath = PathVars.Expand(opts.Target.Path);

        if (!Directory.Exists(sourcePath))
            throw new DirectoryNotFoundException($"Source path does not exist: {sourcePath}");

        // Collection root: where this source's artifacts land inside the target.
        var collectionRoot = opts.AdHoc
            ? targetPath
            : Path.Combine(targetPath, opts.Source.Name);
        Directory.CreateDirectory(collectionRoot);

        var units = UnitDiscovery.Discover(sourcePath);
        var now = DateTimeOffset.Now;

        var manifest = new ManifestWriter.ManifestModel
        {
            Created = now.ToString("yyyy-MM-ddTHH:mm:sszzz"),
            Target = new() { Name = opts.Target.Name, Path = targetPath },
            Source = new() { Name = opts.Source.Name, Path = sourcePath, Mode = opts.Mode.ToString().ToLowerInvariant() },
        };

        var progressList = new List<UnitProgress>(units.Count);
        for (int i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            var selection = FileSelector.Select(unit);
            string output;
            if (opts.PreviewOnly)
            {
                output = opts.Mode == SourceMode.Zip
                    ? (string.IsNullOrEmpty(unit.RelativePath) ? opts.Source.Name : unit.RelativePath.Replace('/', '_')) + $".{now.LocalDateTime:yyyyMMdd}.zip"
                    : (string.IsNullOrEmpty(unit.RelativePath) ? "." : unit.RelativePath);
            }
            else
            {
                output = opts.Mode == SourceMode.Zip
                    ? SnapshotWriter.WriteZip(unit, selection.Files, collectionRoot, opts.Source.Name, now.LocalDateTime)
                    : SnapshotWriter.WriteCopy(unit, selection.Files, collectionRoot);
            }

            var mu = new ManifestWriter.ManifestUnit
            {
                RelativePath = string.IsNullOrEmpty(unit.RelativePath) ? "." : unit.RelativePath,
                Marker = ManifestWriter.MarkerToWire(unit.Marker),
                Template = unit.Template,
                Output = output,
                Files = selection.Files.Count,
                Git = selection.Git is null ? null : new ManifestWriter.ManifestGit
                {
                    Remote = selection.Git.Remote,
                    Branch = selection.Git.Branch,
                    Commit = selection.Git.Commit,
                },
            };
            manifest.Units.Add(mu);

            var progress = new UnitProgress(i + 1, units.Count, unit, selection.Files.Count, output);
            progressList.Add(progress);
            onUnit?.Invoke(progress);
        }

        // Manifest is always written — snapshot and preview both produce one.
        var manifestPath = ManifestWriter.Write(collectionRoot, manifest, now);
        return new RunResult(manifestPath, progressList);
    }
}
