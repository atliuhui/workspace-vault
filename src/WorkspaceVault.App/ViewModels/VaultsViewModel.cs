using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using WorkspaceVault.Core.Config;

namespace WorkspaceVault.App.ViewModels;

public sealed class VaultsViewModel : INotifyPropertyChanged
{
    private VaultSourceViewModel? _selectedSource;
    private string _configPathDisplay = string.Empty;
    private string _statusText = "Load a config or add a source to begin.";
    private string _filterText = string.Empty;

    public ObservableCollection<VaultSourceViewModel> Sources { get; } = new();
    public ObservableCollection<VaultSourceViewModel> FilteredSources { get; } = new();

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (_filterText == value) return;
            _filterText = value;
            OnPropertyChanged();
            RefreshFilter();
        }
    }

    private void RefreshFilter()
    {
        FilteredSources.Clear();
        var q = (_filterText ?? string.Empty).Trim();
        foreach (var s in Sources)
        {
            if (q.Length == 0 ||
                s.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                s.Path.Contains(q, StringComparison.OrdinalIgnoreCase))
                FilteredSources.Add(s);
        }
    }

    public VaultSourceViewModel? SelectedSource
    {
        get => _selectedSource;
        set
        {
            if (ReferenceEquals(_selectedSource, value)) return;
            _selectedSource = value;
            value?.Editor.EnsureLoaded();
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedEditor));
            OnPropertyChanged(nameof(HasSelection));
        }
    }

    public VaultSourceEditorViewModel? SelectedEditor => _selectedSource?.Editor;
    public bool HasSelection => _selectedSource is not null;

    public string ConfigPathDisplay
    {
        get => _configPathDisplay;
        private set { if (_configPathDisplay == value) return; _configPathDisplay = value; OnPropertyChanged(); }
    }

    public string StatusText
    {
        get => _statusText;
        set { if (_statusText == value) return; _statusText = value; OnPropertyChanged(); }
    }

    public void LoadConfig(string? path = null)
    {
        var configPath = path ?? WvConfigLoader.DefaultPath;
        ConfigPathDisplay = File.Exists(configPath) ? configPath : $"{configPath} (not found)";

        var config = WvConfigLoader.LoadOrDefault(path);
        Sources.Clear();
        foreach (var src in config.Sources)
        {
            var name = string.IsNullOrWhiteSpace(src.Name) ? Path.GetFileName(src.Path) : src.Name;
            Sources.Add(new VaultSourceViewModel(name, src.Path));
        }
        StatusText = config.Sources.Count > 0
            ? $"Loaded {config.Sources.Count} source(s) from config."
            : "No sources yet — use + Source to add one.";
        RefreshFilter();
    }

    public VaultSourceViewModel AddAdHocSource(string path)
    {
        var full = Path.GetFullPath(path);
        var name = Path.GetFileName(full);
        var existing = Sources.FirstOrDefault(s =>
            string.Equals(s.Path, full, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) return existing;
        var s = new VaultSourceViewModel(name, full);
        Sources.Add(s);
        PersistSources();
        RefreshFilter();
        return s;
    }

    public void RemoveSource(VaultSourceViewModel source)
    {
        if (!Sources.Remove(source)) return;
        if (ReferenceEquals(_selectedSource, source)) SelectedSource = null;
        PersistSources();
        RefreshFilter();
    }

    private void PersistSources()
    {
        try
        {
            var config = WvConfigLoader.LoadOrDefault();
            config.Sources = Sources.Select(s => new SourceConfig
            {
                Name = s.Name,
                Path = s.Path,
                Mode = SourceMode.Copy,
            }).ToList();
            WvConfigLoader.Save(config);
            StatusText = $"Saved {config.Sources.Count} source(s) to config.";
        }
        catch (Exception ex)
        {
            StatusText = "Failed to save config: " + ex.Message;
            Core.Logging.AppLog.Error("VaultsVM", "PersistSources", ex);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
