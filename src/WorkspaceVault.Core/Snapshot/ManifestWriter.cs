using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace WorkspaceVault.Core.Snapshot;

/// <summary>Writes a <c>.snapshot_YYYYMMDD.yml</c> manifest for one
/// (source, target) pair, following the <c>snapshot-v1</c> schema from README.</summary>
public static class ManifestWriter
{
    public sealed class ManifestModel
    {
        public string Schema { get; set; } = "snapshot-v1";
        public string Created { get; set; } = string.Empty;
        public ManifestTarget Target { get; set; } = new();
        public ManifestSource Source { get; set; } = new();
        public List<ManifestUnit> Units { get; set; } = new();
    }
    public sealed class ManifestTarget { public string Name { get; set; } = ""; public string Path { get; set; } = ""; }
    public sealed class ManifestSource { public string Name { get; set; } = ""; public string Path { get; set; } = ""; public string Mode { get; set; } = "copy"; }
    public sealed class ManifestUnit
    {
        public string RelativePath { get; set; } = "";
        public string Marker { get; set; } = "";
        public string? Template { get; set; }
        public string Output { get; set; } = "";
        public int Files { get; set; }
        public ManifestGit? Git { get; set; }
    }
    public sealed class ManifestGit { public string? Remote { get; set; } public string? Branch { get; set; } public string? Commit { get; set; } }

    /// <summary>Writes the manifest into <paramref name="collectionRoot"/>. The
    /// returned path is the full manifest path.</summary>
    public static string Write(string collectionRoot, ManifestModel model, DateTimeOffset stampFor)
    {
        Directory.CreateDirectory(collectionRoot);
        var name = $".snapshot_{stampFor.LocalDateTime:yyyyMMdd}.yml";
        var full = Path.Combine(collectionRoot, name);

        var serializer = new SerializerBuilder()
            .WithNamingConvention(UnderscoredNamingConvention.Instance)
            .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull)
            .Build();
        File.WriteAllText(full, serializer.Serialize(model));
        return full;
    }

    public static string MarkerToWire(UnitMarker m) => m switch
    {
        UnitMarker.FileKeep => "file",
        UnitMarker.GitIgnore => "git",
        UnitMarker.CodeTemplate => "code-template",
        _ => "unknown",
    };
}
