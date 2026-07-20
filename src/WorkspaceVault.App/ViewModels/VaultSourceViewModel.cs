using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace WorkspaceVault.App.ViewModels;

/// <summary>
/// A configured source directory. Now purely metadata + a lazy right-pane
/// <see cref="Editor"/>. Units are managed inside the editor (unified tree view).
/// </summary>
public sealed class VaultSourceViewModel : INotifyPropertyChanged
{
    private VaultSourceEditorViewModel? _editor;
    private bool _isPendingDelete;

    public VaultSourceViewModel(string name, string path)
    {
        Name = name;
        // Keep the raw string (may contain ${VAR} tokens) so config round-trips preserve
        // it. Consumers doing filesystem I/O should read ExpandedPath instead.
        Path = path;
    }

    public string Name { get; }
    public string Path { get; }
    /// <summary>Env-var-expanded, absolute filesystem path derived from
    /// <see cref="Path"/>. Use for any Directory/File API call.</summary>
    public string ExpandedPath =>
        System.IO.Path.GetFullPath(WorkspaceVault.Core.Utils.PathVars.Expand(Path));
    public string DisplayName => Name;

    /// <summary>Lazily materialised editor for this source's whole tree.</summary>
    public VaultSourceEditorViewModel Editor => _editor ??= new VaultSourceEditorViewModel(this);

    /// <summary>Two-stage delete: first click arms, second confirms.</summary>
    public bool IsPendingDelete
    {
        get => _isPendingDelete;
        set
        {
            if (_isPendingDelete == value) return;
            _isPendingDelete = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowDeleteIdle));
            OnPropertyChanged(nameof(ShowDeleteArmed));
        }
    }

    public bool ShowDeleteIdle => !_isPendingDelete;
    public bool ShowDeleteArmed => _isPendingDelete;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
