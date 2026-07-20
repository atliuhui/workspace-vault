using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using WorkspaceVault.Core.Config;
using WorkspaceVault.Core.Scanners;

namespace WorkspaceVault.App.ViewModels.Scanners;

/// <summary>
/// Drives the MsStore scanner tab: exposes configured MsStore installs, runs
/// <c>winget list --source msstore --accept-source-agreements</c> for the selected entry, merges with the
/// existing CSV, and auto-saves on every checkbox change.
/// </summary>
public sealed class MsStoreScannerViewModel : INotifyPropertyChanged
{
    private MsStoreEntryViewModel? _selectedEntry;
    private string _statusText = string.Empty;
    private bool _isBusy;
    private string _filterText = string.Empty;
    private bool _suppressAutoSave;

    public MsStoreScannerViewModel()
    {
        Entries = new ObservableCollection<MsStoreEntryViewModel>();
        FilteredEntries = new ObservableCollection<MsStoreEntryViewModel>();
        Rows = new ObservableCollection<MsStoreRowViewModel>();
        LoadConfig();
    }

    public ObservableCollection<MsStoreEntryViewModel> Entries { get; }
    public ObservableCollection<MsStoreEntryViewModel> FilteredEntries { get; }
    public ObservableCollection<MsStoreRowViewModel> Rows { get; }

    public MsStoreEntryViewModel? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (ReferenceEquals(_selectedEntry, value)) return;
            _selectedEntry = value;
            OnChanged();
            OnChanged(nameof(HasEntry));
            OnChanged(nameof(OutputPath));
            OnChanged(nameof(ResolvedCommandText));
            ClearRows();
            LoadExistingCsv();
        }
    }

    private void ClearRows()
    {
        foreach (var r in Rows) r.PropertyChanged -= OnRowChanged;
        Rows.Clear();
    }

    private void AddRow(MsStoreRowViewModel row)
    {
        row.PropertyChanged += OnRowChanged;
        Rows.Add(row);
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_suppressAutoSave) return;
        if (e.PropertyName != nameof(MsStoreRowViewModel.IsChecked)) return;
        WriteCsvNow(silent: true);
    }

    private void WriteCsvNow(bool silent)
    {
        if (_selectedEntry is null) return;
        var kept = Rows.Where(r => r.IsChecked && r.State != MsStoreRowState.Missing)
                        .Select(r => r.Record)
                        .ToList();
        try
        {
            MsStoreCsv.Write(ResolveOutput(_selectedEntry), kept);
            StatusText = silent
                ? $"Auto-saved · {kept.Count} row(s) kept."
                : $"Saved {kept.Count} row(s) to {ResolveOutput(_selectedEntry)}.";
        }
        catch (Exception ex)
        {
            StatusText = "Failed to save CSV: " + ex.Message;
            Core.Logging.AppLog.Error("MsStoreVM", "WriteCsv", ex);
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
    public string ResolvedCommandText
    {
        get
        {
            if (_selectedEntry is null) return string.Empty;
            var resolved = MsStoreScanner.ResolveCommand(_selectedEntry.Command);
            return resolved is null
                ? "(no winget found on PATH)"
                : $"command: {resolved}";
        }
    }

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
        foreach (var e in config.Scans.MsStore)
            Entries.Add(new MsStoreEntryViewModel(e.Name, e.Command, e.Output));

        RefreshFilter();
        SelectedEntry = Entries.FirstOrDefault(e => e.Name == previouslySelected) ?? Entries.FirstOrDefault();
        StatusText = Entries.Count == 0 ? "No MsStore entries configured — click + to add one." : $"{Entries.Count} entry(ies) loaded.";
    }

    public MsStoreEntryViewModel AddEntry(string name, string? command)
    {
        var baseName = string.IsNullOrWhiteSpace(name) ? "MsStore" : name!.Trim();
        var unique = MakeUniqueName(baseName);
        var trimmedCommand = string.IsNullOrWhiteSpace(command) ? null : command!.Trim();
        var entry = new MsStoreEntryViewModel(unique, trimmedCommand, null);
        Entries.Add(entry);
        RefreshFilter();
        PersistEntries();
        SelectedEntry = entry;
        return entry;
    }

    public void RemoveEntry(MsStoreEntryViewModel entry)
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
        return baseName + "_" + Guid.NewGuid().ToString("N")[..6];
    }

    public void RefreshFilter()
    {
        FilteredEntries.Clear();
        foreach (var e in Entries)
        {
            if (_filterText.Length == 0
                || e.Name.Contains(_filterText, StringComparison.OrdinalIgnoreCase)
                || (e.Command?.Contains(_filterText, StringComparison.OrdinalIgnoreCase) ?? false))
                FilteredEntries.Add(e);
        }
    }

    private void PersistEntries()
    {
        try
        {
            var config = WvConfigLoader.LoadOrDefault();
            config.Scans.MsStore = Entries.Select(e => new MsStoreScanEntry
            {
                Name = e.Name,
                Command = e.Command,
                Output = e.Output,
            }).ToList();
            WvConfigLoader.Save(config);
            StatusText = $"Saved {config.Scans.MsStore.Count} entry(ies) to config.";
        }
        catch (Exception ex)
        {
            StatusText = "Failed to save config: " + ex.Message;
            Core.Logging.AppLog.Error("MsStoreVM", "PersistEntries", ex);
        }
    }

    private void LoadExistingCsv()
    {
        if (_selectedEntry is null) return;
        _suppressAutoSave = true;
        try
        {
            var csv = MsStoreCsv.ReadOrEmpty(ResolveOutput(_selectedEntry));
            foreach (var r in csv)
                AddRow(MsStoreRowViewModel.Existing(r, true));
            StatusText = csv.Count == 0
                ? "No CSV yet — click Scan to inventory installed packages."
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
            var Command = _selectedEntry.Command;
            var scan = await Task.Run(() => MsStoreScanner.Scan(Command));
            _suppressAutoSave = true;
            try { MergeIntoRows(scan); }
            finally { _suppressAutoSave = false; }
            var newCount = Rows.Count(r => r.State == MsStoreRowState.New);
            var keptCount = Rows.Count(r => r.State == MsStoreRowState.Existing);
            var missingCount = Rows.Count(r => r.State == MsStoreRowState.Missing);
            StatusText = $"Scan complete: {keptCount} existing · {newCount} new · {missingCount} missing.";
            WriteCsvNow(silent: true);
        }
        catch (Exception ex)
        {
            StatusText = "Scan failed: " + ex.Message;
            Core.Logging.AppLog.Error("MsStoreVM", "Scan", ex);
        }
        finally { IsBusy = false; }
    }

    private void MergeIntoRows(IReadOnlyList<MsStoreRecord> scan)
    {
        // Key by Id — Microsoft Store product ids are unique, whereas the
        // localized Name can theoretically repeat.
        var priorChecked = Rows
            .Where(r => r.State != MsStoreRowState.New)
            .ToDictionary(r => r.Id, r => r.IsChecked, StringComparer.OrdinalIgnoreCase);
        var priorRecords = Rows
            .ToDictionary(r => r.Id, r => r.Record, StringComparer.OrdinalIgnoreCase);

        ClearRows();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var r in scan)
        {
            seen.Add(r.Id);
            if (priorChecked.TryGetValue(r.Id, out var wasChecked))
                AddRow(MsStoreRowViewModel.Existing(r, wasChecked));
            else
                AddRow(MsStoreRowViewModel.New(r));
        }

        foreach (var kv in priorRecords)
            if (!seen.Contains(kv.Key))
                AddRow(MsStoreRowViewModel.Missing(kv.Value));
    }

    public string ResolveOutput(MsStoreEntryViewModel entry) =>
        WorkspaceVault.Core.Config.ScanDefaults.ResolveOutputFile(entry.Output, WorkspaceVault.Core.Config.ScanDefaults.MsStoreFolder, entry.Name);

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class MsStoreEntryViewModel : INotifyPropertyChanged
{
    private bool _isPendingDelete;

    public MsStoreEntryViewModel(string name, string? command, string? output)
    {
        Name = name;
        Command = command;
        Output = output;
    }

    public string Name { get; }
    public string? Command { get; }
    public string? Output { get; }
    public string CommandDisplay => string.IsNullOrWhiteSpace(Command) ? "(auto)" : Command!;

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

public enum MsStoreRowState { Existing, New, Missing }

public sealed class MsStoreRowViewModel : INotifyPropertyChanged
{
    private bool _isChecked;

    private MsStoreRowViewModel(MsStoreRecord record, MsStoreRowState state, bool isChecked)
    {
        Record = record;
        State = state;
        _isChecked = isChecked;
    }

    public static MsStoreRowViewModel Existing(MsStoreRecord r, bool isChecked) => new(r, MsStoreRowState.Existing, isChecked);
    public static MsStoreRowViewModel New(MsStoreRecord r) => new(r, MsStoreRowState.New, false);
    public static MsStoreRowViewModel Missing(MsStoreRecord r) => new(r, MsStoreRowState.Missing, false);

    public MsStoreRecord Record { get; }
    public MsStoreRowState State { get; }
    public string Id => Record.Id;
    public string Name => Record.Name;
    public string Version => Record.Version;
    public string StateLabel => State switch
    {
        MsStoreRowState.Existing => "existing",
        MsStoreRowState.New => "new",
        MsStoreRowState.Missing => "missing",
        _ => "",
    };
    public bool IsMissing => State == MsStoreRowState.Missing;

    public bool IsChecked
    {
        get => _isChecked;
        set { if (_isChecked == value) return; _isChecked = value; OnChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}


