using System.Reflection;

namespace WorkspaceVault.Core.Snapshot;

/// <summary>
/// Maps well-known project marker files to a bundled <c>.gitignore</c> template,
/// and loads those templates from the embedded resources shipped in this assembly.
/// </summary>
public static class CodeTemplateRegistry
{
    // Rules are checked in order per directory; the first match wins.
    // The template string returned is the *manifest-friendly* name and is
    // resolved back to a bundled resource by <see cref="LoadTemplate"/>.
    private static readonly (Func<string, bool> IsMarker, string Template)[] Rules =
    {
        (n => n.EndsWith(".sln", StringComparison.OrdinalIgnoreCase), "csharp"),
        (n => n.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase), "csharp"),
        (n => n.Equals("package.json", StringComparison.OrdinalIgnoreCase), "nodejs"),
        (n => n.Equals("pyproject.toml", StringComparison.OrdinalIgnoreCase) || n.Equals("requirements.txt", StringComparison.OrdinalIgnoreCase) || n.Equals("setup.py", StringComparison.OrdinalIgnoreCase), "python"),
        (n => n.Equals("project.godot", StringComparison.OrdinalIgnoreCase), "godot"),
    };

    private static readonly Dictionary<string, string> TemplateToResource = new(StringComparer.OrdinalIgnoreCase)
    {
        ["csharp"] = "VisualStudio",
        ["nodejs"] = "Node",
        ["python"] = "Python",
        ["godot"] = "Godot",
    };

    /// <summary>
    /// Inspects the immediate contents of <paramref name="directoryPath"/> and returns
    /// the matching template name, or null if no marker file is present.
    /// </summary>
    public static string? DetectTemplate(string directoryPath)
    {
        IEnumerable<string> entries;
        try
        {
            entries = Directory.EnumerateFiles(directoryPath).Select(Path.GetFileName)!;
        }
        catch (UnauthorizedAccessException) { return null; }
        catch (IOException) { return null; }

        var names = entries.Where(n => n is not null).Select(n => n!).ToArray();
        foreach (var (isMarker, template) in Rules)
        {
            if (names.Any(isMarker))
                return template;
        }
        return null;
    }

    private static readonly Dictionary<string, string> _cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Loads a bundled template's raw text.</summary>
    public static string LoadTemplate(string templateName)
    {
        if (_cache.TryGetValue(templateName, out var cached))
            return cached;

        var resourceBase = TemplateToResource.TryGetValue(templateName, out var mapped)
            ? mapped
            : templateName;
        var asm = typeof(CodeTemplateRegistry).Assembly;
        var resourceName = $"WorkspaceVault.Core.Assets.gitignore.{resourceBase}.gitignore";
        using var stream = asm.GetManifestResourceStream(resourceName)
            ?? throw new FileNotFoundException($"Embedded template not found: {resourceName}");
        using var reader = new StreamReader(stream);
        var text = reader.ReadToEnd();
        _cache[templateName] = text;
        return text;
    }
}
