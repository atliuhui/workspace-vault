using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using WorkspaceVault.Core.Config;
using WorkspaceVault.Core.Scanners;

namespace WorkspaceVault.App.ViewModels.Scanners;

/// <summary>
/// Drives the GitRepo scanner tab: exposes configured scan entries, runs a
/// scan for the selected entry, merges results with the existing CSV, and
/// writes back the checked rows on Save.
/// </summary>
public sealed class GitRepoScannerViewModel : INotifyPropertyChanged
{
    private GitRepoEntryViewModel? _selectedEntry;
    private string _statusText = string.Empty;
    private bool _isBusy;
    private string _filterText = string.Empty;
    private bool _suppressAutoSave;

    public GitRepoScannerViewModel()
    {
        Entries = new ObservableCollection<GitRepoEntryViewModel>();
        FilteredEntries = new ObservableCollection<GitRepoEntryViewModel>();
        Rows = new ObservableCollection<GitRepoRowViewModel>();
        LoadConfig();
    }

    public ObservableCollection<GitRepoEntryViewModel> Entries { get; }
    public ObservableCollection<GitRepoEntryViewModel> FilteredEntries { get; }
    public ObservableCollection<GitRepoRowViewModel> Rows { get; }

    public GitRepoEntryViewModel? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (ReferenceEquals(_selectedEntry, value)) return;
            _selectedEntry = value;
            OnChanged();
            OnChanged(nameof(HasEntry));
            OnChanged(nameof(OutputPath));
            ClearRows();
            LoadExistingCsv();
        }
    }

    private void ClearRows()
    {
        foreach (var r in Rows) r.PropertyChanged -= OnRowChanged;
        Rows.Clear();
    }

    private void AddRow(GitRepoRowViewModel row)
    {
        row.PropertyChanged += OnRowChanged;
        Rows.Add(row);
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_suppressAutoSave) return;
        if (e.PropertyName != nameof(GitRepoRowViewModel.IsChecked)) return;
        WriteCsvNow(silent: true);
    }

    private void WriteCsvNow(bool silent)
    {
        if (_selectedEntry is null) return;
        var kept = Rows.Where(r => r.IsChecked && r.State != GitRepoRowState.Missing)
                        .Select(r => r.Record)
                        .ToList();
        try
        {
            GitRepoCsv.Write(ResolveOutput(_selectedEntry), kept);
            if (!silent)
                StatusText = $"Saved {kept.Count} row(s) to {ResolveOutput(_selectedEntry)}.";
            else
                StatusText = $"Auto-saved · {kept.Count} row(s) kept.";
        }
        catch (Exception ex)
        {
            StatusText = "Failed to save CSV: " + ex.Message;
            Core.Logging.AppLog.Error("GitRepoVM", "WriteCsv", ex);
        }
    }

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (_filterText == value) return;
            _filterText = value ?? string.Empty;
            OnChanged();
            RefreshFilter();
        }
    }

    public bool HasEntry => _selectedEntry is not null;
    public string OutputPath => _selectedEntry is null ? string.Empty : ResolveOutput(_selectedEntry);

    public string StatusText
    {
        get => _statusText;
        private set { if (_statusText == value) return; _statusText = value; OnChanged(); }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set { if (_isBusy == value) return; _isBusy = value; OnChanged(); }
    }

    public void LoadConfig()
    {
        var config = WvConfigLoader.LoadOrDefault();
        var previouslySelected = _selectedEntry?.Name;
        Entries.Clear();
        foreach (var e in config.Scans.GitRepo)
            Entries.Add(new GitRepoEntryViewModel(e.Name, e.Path, e.Output));

        RefreshFilter();
        SelectedEntry = Entries.FirstOrDefault(e => e.Name == previouslySelected) ?? Entries.FirstOrDefault();
        StatusText = Entries.Count == 0 ? "No git_repo entries configured — click + to add one." : $"{Entries.Count} entry(ies) loaded.";
    }

    /// <summary>Add an entry via UI. Name defaults to the folder name;
    /// suffixed with a numeric tag if that name is already taken.</summary>
    public GitRepoEntryViewModel AddEntry(string path, string? name = null)
    {
        var full = Path.GetFullPath(path);
        var baseName = string.IsNullOrWhiteSpace(name) ? Path.GetFileName(full.TrimEnd('\\', '/')) : name!.Trim();
        if (string.IsNullOrWhiteSpace(baseName)) baseName = "Scan";
        var unique = MakeUniqueName(baseName);
        var entry = new GitRepoEntryViewModel(unique, full, null);
        Entries.Add(entry);
        RefreshFilter();
        PersistEntries();
        SelectedEntry = entry;
        return entry;
    }

    public void RemoveEntry(GitRepoEntryViewModel entry)
    {
        if (!Entries.Remove(entry)) return;
        if (ReferenceEquals(_selectedEntry, entry)) SelectedEntry = null;
        RefreshFilter();
        PersistEntries();
    }

    private string MakeUniqueName(string baseName)
    {
        var existing = new HashSet<string>(Entries.Select(e => e.Name), StringComparer.OrdinalIgnoreCase);
        if (!existing.Contains(baseName)) return baseName;
        for (int i = 2; i < 1000; i++)
        {
            var candidate = $"{baseName}_{i}";
            if (!existing.Contains(candidate)) return candidate;
        }
        return baseName + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
    }

    private void RefreshFilter()
    {
        FilteredEntries.Clear();
        var q = _filterText?.Trim() ?? string.Empty;
        foreach (var e in Entries)
        {
            if (q.Length == 0 ||
                e.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                e.Path.Contains(q, StringComparison.OrdinalIgnoreCase))
                FilteredEntries.Add(e);
        }
    }

    private void PersistEntries()
    {
        try
        {
            var config = WvConfigLoader.LoadOrDefault();
            config.Scans.GitRepo = Entries.Select(e => new GitRepoScanEntry
            {
                Name = e.Name,
                Path = e.Path,
                Output = e.Output,
            }).ToList();
            WvConfigLoader.Save(config);
            StatusText = $"Saved {config.Scans.GitRepo.Count} entry(ies) to config.";
        }
        catch (Exception ex)
        {
            StatusText = "Failed to save config: " + ex.Message;
            Core.Logging.AppLog.Error("GitRepoVM", "PersistEntries", ex);
        }
    }

    /// <summary>Load the existing CSV for the selected entry so rows appear
    /// pre-checked / marked missing before any scan is run.</summary>
    private void LoadExistingCsv()
    {
        if (_selectedEntry is null) return;
        _suppressAutoSave = true;
        try
        {
            var csv = GitRepoCsv.ReadOrEmpty(ResolveOutput(_selectedEntry));
            foreach (var r in csv)
                // Rows sourced from CSV are considered checked by default so
                // they survive round-tripping. After a scan they become
                // "existing" (still checked) or "missing" (locked, unchecked).
                AddRow(GitRepoRowViewModel.Existing(r, true));
            StatusText = csv.Count == 0
                ? "No CSV yet — click Scan to inventory the folder."
                : $"{csv.Count} row(s) loaded from CSV. Click Scan to refresh.";
        }
        finally { _suppressAutoSave = false; }
    }

    public async Task ScanAsync()
    {
        if (_selectedEntry is null || IsBusy) return;
        IsBusy = true;
        StatusText = "Scanning…";
        try
        {
            var path = _selectedEntry.Path;
            var scan = await Task.Run(() => GitRepoScanner.Scan(path));
            _suppressAutoSave = true;
            try { MergeIntoRows(scan); }
            finally { _suppressAutoSave = false; }
            var newCount = Rows.Count(r => r.State == GitRepoRowState.New);
            var keptCount = Rows.Count(r => r.State == GitRepoRowState.Existing);
            var missingCount = Rows.Count(r => r.State == GitRepoRowState.Missing);
            StatusText = $"Scan complete: {keptCount} existing · {newCount} new · {missingCount} missing.";
        }
        finally { IsBusy = false; }
    }

    private void MergeIntoRows(IReadOnlyList<GitRepoRecord> scan)
    {
        var priorChecked = Rows
            .Where(r => r.State != GitRepoRowState.New)
            .ToDictionary(r => r.RelativePath, r => r.IsChecked, StringComparer.OrdinalIgnoreCase);
        var priorRecords = Rows
            .ToDictionary(r => r.RelativePath, r => r.Record, StringComparer.OrdinalIgnoreCase);

        ClearRows();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var r in scan)
        {
            seen.Add(r.RelativePath);
            if (priorChecked.TryGetValue(r.RelativePath, out var wasChecked))
                AddRow(GitRepoRowViewModel.Existing(r, wasChecked));
            else
                AddRow(GitRepoRowViewModel.New(r));
        }

        foreach (var kv in priorRecords)
        {
            if (seen.Contains(kv.Key)) continue;
            AddRow(GitRepoRowViewModel.Missing(kv.Value));
        }
    }

    private static string ResolveOutput(GitRepoEntryViewModel entry) =>
        WorkspaceVault.Core.Config.ScanDefaults.ResolveOutputFile(entry.Output, WorkspaceVault.Core.Config.ScanDefaults.GitRepoFolder, entry.Name);

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class GitRepoEntryViewModel : INotifyPropertyChanged
{
    private bool _isPendingDelete;

    public GitRepoEntryViewModel(string name, string path, string? output)
    {
        Name = name;
        Path = path;
        Output = output;
    }

    public string Name { get; }
    public string Path { get; }
    public string? Output { get; }
    public string Display => string.IsNullOrEmpty(Path) ? Name : $"{Name}  —  {Path}";

    public bool IsPendingDelete
    {
        get => _isPendingDelete;
        set
        {
            if (_isPendingDelete == value) return;
            _isPendingDelete = value;
            OnChanged();
            OnChanged(nameof(ShowDeleteIdle));
            OnChanged(nameof(ShowDeleteArmed));
        }
    }
    public bool ShowDeleteIdle => !_isPendingDelete;
    public bool ShowDeleteArmed => _isPendingDelete;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public enum GitRepoRowState { Existing, New, Missing }

public sealed class GitRepoRowViewModel : INotifyPropertyChanged
{
    private bool _isChecked;

    private GitRepoRowViewModel(GitRepoRecord record, GitRepoRowState state, bool isChecked)
    {
        Record = record;
        State = state;
        _isChecked = isChecked;
    }

    public static GitRepoRowViewModel Existing(GitRepoRecord r, bool isChecked) => new(r, GitRepoRowState.Existing, isChecked);
    public static GitRepoRowViewModel New(GitRepoRecord r) => new(r, GitRepoRowState.New, false);
    public static GitRepoRowViewModel Missing(GitRepoRecord r) => new(r, GitRepoRowState.Missing, false);

    public GitRepoRecord Record { get; }
    public GitRepoRowState State { get; }
    public string RelativePath => Record.RelativePath;
    public string RemoteUrl => Record.RemoteUrl;
    public string Branch => Record.Branch;
    public string CommitShaShort => Record.CommitSha.Length >= 7 ? Record.CommitSha[..7] : Record.CommitSha;
    public string StateLabel => State switch
    {
        GitRepoRowState.Existing => "existing",
        GitRepoRowState.New => "new",
        GitRepoRowState.Missing => "missing",
        _ => "",
    };
    public bool IsMissing => State == GitRepoRowState.Missing;

    public bool IsChecked
    {
        get => _isChecked;
        set { if (_isChecked == value) return; _isChecked = value; OnChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
