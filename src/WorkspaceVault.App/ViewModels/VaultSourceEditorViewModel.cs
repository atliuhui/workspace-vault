using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using WorkspaceVault.Core.FileKeep;
using WorkspaceVault.Core.Logging;

namespace WorkspaceVault.App.ViewModels;

/// <summary>
/// Right-pane editor for one source. Shows a unified directory tree; every folder can
/// author (+) or remove (×) its own <c>.filekeep</c>. Once a folder (or an ancestor)
/// is a unit, checkboxes appear on that subtree and toggles are written back to the
/// appropriate <c>.filekeep</c> on Save.
/// </summary>
public sealed class VaultSourceEditorViewModel : INotifyPropertyChanged, IVaultTreeHost
{
    private readonly VaultSourceViewModel _source;
    private readonly HashSet<string> _unitPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _orphanUnits = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _dirtyUnits = new(StringComparer.OrdinalIgnoreCase);
    private VaultNodeViewModel? _root;
    private bool _loaded;
    private bool _suppressDirty;
    private string _statusText = string.Empty;

    public VaultSourceEditorViewModel(VaultSourceViewModel source) => _source = source;

    public VaultSourceViewModel Source => _source;
    public string SourcePath => _source.Path;

    // Flat visible list — bound to ListBox with virtualization. Rebuilt as a whole
    // ObservableCollection whenever nodes are expanded/collapsed to avoid per-insert
    // CollectionChanged storms that would make the virtualizing panel jitter.
    private ObservableCollection<VaultNodeViewModel> _flatRows = new();
    public ObservableCollection<VaultNodeViewModel> FlatRows
    {
        get => _flatRows;
        private set { _flatRows = value; OnPropertyChanged(); }
    }

    public bool IsDirty => _dirtyUnits.Count > 0;

    public string StatusText
    {
        get => IsDirty ? $"Unsaved changes in {_dirtyUnits.Count} unit(s)" : _statusText;
        private set { if (_statusText == value) return; _statusText = value; OnPropertyChanged(); }
    }

    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        DiscoverUnits();
        RecomputeOrphans();
        _root = new VaultNodeViewModel(this, parent: null, _source.ExpandedPath, isDirectory: true);
        _root.HasFileKeep = HasUnitFileAt(_source.ExpandedPath);
        _root.OwningUnitPath = OwningUnitFor(_source.ExpandedPath);
        _root.EnsureChildrenLoaded();
        _root.IsExpanded = true;

        _suppressDirty = true;
        try
        {
            // Apply outermost-first so nested units' node ownership isn't disturbed.
            // Orphan units are applied too — their rules are still editable in the UI;
            // the "orphan" state is only a warning that the parent excludes them at backup time.
            foreach (var unitPath in _unitPaths.OrderBy(p => p.Length).ToList())
                ApplyUnitRules(unitPath);
        }
        finally { _suppressDirty = false; }

        RebuildFlatRows();
        var orphans = _orphanUnits.Count;
        var effective = _unitPaths.Count - orphans;
        StatusText = _unitPaths.Count == 0
            ? "No .filekeep yet — click + on a folder to author one."
            : orphans == 0
                ? $"{effective} unit(s) loaded."
                : $"{effective} unit(s) loaded, {orphans} orphan (parent excludes them).";
    }

    // --- Flat-list projection -----------------------------------------------

    private void RebuildFlatRows()
    {
        if (_root is null) { FlatRows = new ObservableCollection<VaultNodeViewModel>(); return; }
        var list = new List<VaultNodeViewModel> { _root };
        CollectVisibleDescendants(_root, list);
        FlatRows = new ObservableCollection<VaultNodeViewModel>(list);
    }

    private static void CollectVisibleDescendants(VaultNodeViewModel node, List<VaultNodeViewModel> sink)
    {
        if (!node.IsExpanded) return;
        var children = node.Children;
        if (children is null) return;
        foreach (var c in children)
        {
            sink.Add(c);
            if (c.IsExpanded) CollectVisibleDescendants(c, sink);
        }
    }

    public async Task ToggleExpandAsync(VaultNodeViewModel node)
    {
        if (!node.IsDirectory) return;
        if (node.IsExpanded) CollapseNode(node);
        else await ExpandNodeAsync(node);
    }

    private async Task ExpandNodeAsync(VaultNodeViewModel node)
    {
        if (!node.IsDirectory || node.IsExpanded) return;
        await node.EnsureChildrenLoadedAsync();
        node.IsExpanded = true;
        var idx = _flatRows.IndexOf(node);
        if (idx < 0) return;
        var children = node.Children;
        if (children is null || children.Count == 0)
        {
            // Empty directory — chevron flips but no rows to add.
            return;
        }
        var toInsert = new List<VaultNodeViewModel>();
        foreach (var c in children)
        {
            toInsert.Add(c);
            if (c.IsExpanded) CollectVisibleDescendants(c, toInsert);
        }
        var newList = new List<VaultNodeViewModel>(_flatRows.Count + toInsert.Count);
        for (var i = 0; i <= idx; i++) newList.Add(_flatRows[i]);
        newList.AddRange(toInsert);
        for (var i = idx + 1; i < _flatRows.Count; i++) newList.Add(_flatRows[i]);
        FlatRows = new ObservableCollection<VaultNodeViewModel>(newList);
    }

    private void CollapseNode(VaultNodeViewModel node)
    {
        if (!node.IsExpanded) return;
        node.IsExpanded = false;
        var idx = _flatRows.IndexOf(node);
        if (idx < 0) return;
        var depth = node.Depth;
        var end = idx + 1;
        while (end < _flatRows.Count && _flatRows[end].Depth > depth) end++;
        if (end == idx + 1) return;
        var newList = new List<VaultNodeViewModel>(_flatRows.Count - (end - idx - 1));
        for (var i = 0; i <= idx; i++) newList.Add(_flatRows[i]);
        for (var i = end; i < _flatRows.Count; i++) newList.Add(_flatRows[i]);
        FlatRows = new ObservableCollection<VaultNodeViewModel>(newList);
    }

    /// <summary>Re-scan a directory node from disk and refresh its visible subtree.</summary>
    public async Task RefreshFlatSubtreeAsync(VaultNodeViewModel node)
    {
        if (!node.IsDirectory) return;
        // Collapse first so its old descendants disappear from the flat list.
        if (node.IsExpanded) CollapseNode(node);
        node.ResetChildrenForReload();
        // Reapply rules for this subtree after children are re-loaded (async, then callback).
        node.IsExpanded = true;
        await node.EnsureChildrenLoadedAsync();
        ReapplyRulesUnder(node.FullPath);
        // Now insert the fresh children into the flat list.
        var idx = _flatRows.IndexOf(node);
        if (idx < 0) return;
        var children = node.Children;
        if (children is null || children.Count == 0) return;
        var toInsert = new List<VaultNodeViewModel>();
        foreach (var c in children) toInsert.Add(c);
        var newList = new List<VaultNodeViewModel>(_flatRows.Count + toInsert.Count);
        for (var i = 0; i <= idx; i++) newList.Add(_flatRows[i]);
        newList.AddRange(toInsert);
        for (var i = idx + 1; i < _flatRows.Count; i++) newList.Add(_flatRows[i]);
        FlatRows = new ObservableCollection<VaultNodeViewModel>(newList);
    }

    private void RecomputeOrphans()
    {
        _orphanUnits.Clear();
        foreach (var u in _unitPaths)
            if (ComputeIsOrphan(u)) _orphanUnits.Add(u.TrimEnd(Path.DirectorySeparatorChar));
    }

    private void DiscoverUnits()
    {
        _unitPaths.Clear();
        if (!Directory.Exists(_source.ExpandedPath)) return;
        foreach (var d in UnitScanner.DiscoverUnits(_source.ExpandedPath))
            _unitPaths.Add(Path.GetFullPath(d));
    }

    private void ApplyUnitRules(string unitPath)
    {
        var rules = FileKeepDocument.Load(unitPath);
        foreach (var r in rules)
        {
            if (r.Kind == FileKeepKind.Raw) continue;
            var target = string.IsNullOrEmpty(r.Path)
                ? unitPath
                : Path.GetFullPath(Path.Combine(unitPath, r.Path.Replace('/', Path.DirectorySeparatorChar)));
            var node = FindNodeByFullPath(target, r.Kind == FileKeepKind.Directory);
            if (node is null) continue;
            // Only apply to nodes owned by this unit — a rule that reaches into a nested
            // unit's subtree must not overwrite that unit's own decisions.
            if (!string.Equals(node.OwningUnitPath, unitPath, StringComparison.OrdinalIgnoreCase))
                continue;
            node.Decision = r.Include ? VaultDecision.Include : VaultDecision.Exclude;
        }
    }

    private VaultNodeViewModel? FindNodeByFullPath(string fullPath, bool expectDirectory)
    {
        if (_root is null) return null;
        var rootPath = _source.ExpandedPath.TrimEnd(Path.DirectorySeparatorChar);
        var target = fullPath.TrimEnd(Path.DirectorySeparatorChar);
        if (string.Equals(target, rootPath, StringComparison.OrdinalIgnoreCase)) return _root;
        var rel = Path.GetRelativePath(rootPath, target).Replace('\\', '/');
        if (rel.StartsWith("..")) return null;
        var parts = rel.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var current = _root;
        foreach (var part in parts)
        {
            if (!current.IsDirectory) return null;
            current.EnsureChildrenLoaded();
            var next = current.Children?.FirstOrDefault(c =>
                string.Equals(c.Name, part, StringComparison.OrdinalIgnoreCase));
            if (next is null) return null;
            current = next;
        }
        return (expectDirectory && !current.IsDirectory) ? null : current;
    }

    // --- IVaultTreeHost -----------------------------------------------------

    string IVaultTreeHost.RootPath => _source.ExpandedPath;

    // Bumped by every mutation the tree cares about (MarkDirty, CreateUnitAt,
    // DeleteUnitAt, ReapplyRulesUnder). Nodes read it to short-circuit their
    // IsChecked getter — see VaultNodeViewModel._cachedRulesVersion.
    private long _rulesVersion;
    long IVaultTreeHost.RulesVersion => _rulesVersion;

    public string? OwningUnitFor(string fullPath)
    {
        var target = Path.GetFullPath(fullPath).TrimEnd(Path.DirectorySeparatorChar);
        string? best = null;
        foreach (var u in _unitPaths)
        {
            var candidate = u.TrimEnd(Path.DirectorySeparatorChar);
            if (string.Equals(candidate, target, StringComparison.OrdinalIgnoreCase)
                || IsProperAncestor(candidate, target))
            {
                // Deepest unit wins — nested .filekeep governs its subtree.
                if (best is null || candidate.Length > best.Length) best = candidate;
            }
        }
        return best;
    }

    public bool HasUnitFileAt(string fullPath)
    {
        var target = Path.GetFullPath(fullPath).TrimEnd(Path.DirectorySeparatorChar);
        return _unitPaths.Contains(target);
    }

    public bool IsOrphanUnit(string unitPath)
    {
        var target = Path.GetFullPath(unitPath).TrimEnd(Path.DirectorySeparatorChar);
        return _orphanUnits.Contains(target);
    }

    private string? FindParentUnit(string unitPath)
    {
        var target = unitPath.TrimEnd(Path.DirectorySeparatorChar);
        string? best = null;
        foreach (var u in _unitPaths)
        {
            var candidate = u.TrimEnd(Path.DirectorySeparatorChar);
            if (!IsProperAncestor(candidate, target)) continue;
            if (best is null || candidate.Length > best.Length) best = candidate;
        }
        return best;
    }

    /// <summary>A nested unit is an orphan when the parent unit's rules do not include the path where this unit lives —
    /// its rules can never take effect because the parent excludes this subtree.</summary>
    private bool ComputeIsOrphan(string unitPath)
    {
        var parent = FindParentUnit(unitPath);
        if (parent is null) return false;
        var rules = FileKeepDocument.Load(parent);
        var rel = Path.GetRelativePath(parent, unitPath).Replace('\\', '/');
        // Walk from the nested-unit path upward inside the parent unit, deepest first.
        // Return not-orphan on first explicit Include, orphan on first explicit Exclude,
        // and orphan by default (parent excludes everything unless included).
        var cur = rel;
        while (!string.IsNullOrEmpty(cur) && cur != ".")
        {
            foreach (var r in rules)
            {
                if (r.Kind == FileKeepKind.Raw) continue;
                var rp = r.Path?.Replace('\\', '/');
                if (string.Equals(rp, cur, StringComparison.OrdinalIgnoreCase))
                    return !r.Include;
            }
            var i = cur.LastIndexOf('/');
            cur = i < 0 ? string.Empty : cur.Substring(0, i);
        }
        return true; // default: parent excludes unless explicitly included
    }

    private static bool IsProperAncestor(string ancestor, string descendant)
    {
        if (descendant.Length <= ancestor.Length + 1) return false;
        if (!descendant.StartsWith(ancestor, StringComparison.OrdinalIgnoreCase)) return false;
        var sep = descendant[ancestor.Length];
        return sep == Path.DirectorySeparatorChar || sep == Path.AltDirectorySeparatorChar;
    }

    void IVaultTreeHost.MarkDirty(VaultNodeViewModel node)
    {
        _rulesVersion++;
        if (_suppressDirty) return;
        if (node.OwningUnitPath is null) return;
        _dirtyUnits.Add(node.OwningUnitPath);
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(StatusText));
        _ = AutoSaveAsync();
    }

    private async Task AutoSaveAsync()
    {
        try { await SaveAsync(); }
        catch (Exception ex)
        {
            AppLog.Error("VaultEditor", "AutoSave failed", ex);
            StatusText = "Auto-save failed: " + ex.Message;
        }
    }

    public void ReapplyRulesUnder(string fullPath)
    {
        _rulesVersion++;
        var full = Path.GetFullPath(fullPath).TrimEnd(Path.DirectorySeparatorChar);
        var owner = OwningUnitFor(full);
        _suppressDirty = true;
        try
        {
            if (owner is not null) ApplyUnitRules(owner);
            foreach (var u in _unitPaths.OrderBy(p => p.Length))
            {
                var utrim = u.TrimEnd(Path.DirectorySeparatorChar);
                if (string.Equals(utrim, full, StringComparison.OrdinalIgnoreCase)
                    || IsProperAncestor(full, utrim))
                    ApplyUnitRules(u);
            }
        }
        finally { _suppressDirty = false; }
    }

    void IVaultTreeHost.ClearPendingDeletes(VaultNodeViewModel? except)
    {
        if (_root is null) return;
        foreach (var n in _root.EnumerateAllLoadedDescendants().Prepend(_root))
            if (!ReferenceEquals(n, except) && n.IsPendingDelete) n.IsPendingDelete = false;
    }

    void IVaultTreeHost.CreateUnitAt(string fullPath)
    {
        _rulesVersion++;
        var full = Path.GetFullPath(fullPath).TrimEnd(Path.DirectorySeparatorChar);
        var fk = Path.Combine(full, FileKeepDocument.FileName);
        try
        {
            if (!File.Exists(fk))
                File.WriteAllText(fk, "# .filekeep — authored via Workspace Vault\n");
            _unitPaths.Add(full);
            AppLog.Info("VaultEditor", $"Created unit at {full}");
        }
        catch (Exception ex)
        {
            AppLog.Error("VaultEditor", "CreateUnitAt failed", ex);
            StatusText = "Create failed: " + ex.Message;
            return;
        }
        RefreshOwnershipUnder(full);
        RecomputeOrphans();
        RefreshOwnershipUnder(full);
        StatusText = $"Unit created at {full}";
    }

    void IVaultTreeHost.DeleteUnitAt(string fullPath)
    {
        _rulesVersion++;
        var full = Path.GetFullPath(fullPath).TrimEnd(Path.DirectorySeparatorChar);
        var fk = Path.Combine(full, FileKeepDocument.FileName);
        try
        {
            if (File.Exists(fk)) File.Delete(fk);
            _unitPaths.Remove(full);
            _dirtyUnits.Remove(full);
            AppLog.Info("VaultEditor", $"Deleted unit at {full}");
        }
        catch (Exception ex)
        {
            AppLog.Error("VaultEditor", "DeleteUnitAt failed", ex);
            StatusText = "Delete failed: " + ex.Message;
            return;
        }
        // Clear any per-node decisions in the subtree that were owned by this unit — they
        // no longer belong to any unit (or are absorbed by an ancestor unit that has its
        // own rules and shouldn't accidentally see these overrides). Suppress dirty so
        // the auto-save doesn't try to write to the just-deleted unit.
        var subtree = FindNodeByFullPath(full, expectDirectory: true);
        if (subtree is not null)
        {
            var oldOwner = full;
            _suppressDirty = true;
            try
            {
                foreach (var d in subtree.EnumerateAllLoadedDescendants().Prepend(subtree))
                {
                    if (string.Equals(d.OwningUnitPath, oldOwner, StringComparison.OrdinalIgnoreCase))
                        d.Decision = VaultDecision.Inherit;
                }
            }
            finally { _suppressDirty = false; }
        }
        RefreshOwnershipUnder(full);
        RecomputeOrphans();
        RefreshOwnershipUnder(full);
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(StatusText));
        StatusText = $"Unit removed at {full}";
    }

    private void RefreshOwnershipUnder(string fullPath)
    {
        var node = FindNodeByFullPath(fullPath, expectDirectory: true);
        node?.RefreshOwnershipRecursive();
    }

    // --- Save ---------------------------------------------------------------

    public async Task SaveAsync()
    {
        if (_root is null || _dirtyUnits.Count == 0) return;
        _suppressDirty = true;
        try
        {
            foreach (var unitPath in _dirtyUnits.ToList())
            {
                var rules = BuildRulesForUnit(unitPath).ToList();
                await FileKeepDocument.SaveAsync(unitPath, rules,
                    header: "Generated by Workspace Vault. '+ path' or '+ dir/**/*' includes; '-' excludes.");
                AppLog.Info("VaultEditor", $"Saved {rules.Count} rule(s) → {unitPath}");
            }
            _dirtyUnits.Clear();
            OnPropertyChanged(nameof(IsDirty));
            StatusText = "Saved.";
        }
        finally { _suppressDirty = false; }
    }

    private IEnumerable<FileKeepRule> BuildRulesForUnit(string unitPath)
    {
        if (_root is null) yield break;
        foreach (var n in _root.EnumerateAllLoadedDescendants().Prepend(_root))
        {
            if (n.Decision == VaultDecision.Inherit) continue;
            if (!string.Equals(n.OwningUnitPath, unitPath, StringComparison.OrdinalIgnoreCase)) continue;
            var rel = n.UnitRelativePath;
            if (string.IsNullOrEmpty(rel)) continue; // unit-root itself: no useful rule
            bool include = n.Decision == VaultDecision.Include;
            if (n.IsDirectory)
                yield return new FileKeepRule(include, FileKeepKind.Directory, rel, rel + "/**/*");
            else
                yield return new FileKeepRule(include, FileKeepKind.File, rel, rel);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
