using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using WorkspaceVault.Core.FileKeep;

namespace WorkspaceVault.App.ViewModels;

public enum VaultDecision { Inherit, Include, Exclude }

/// <summary>
/// A directory or file node in the source tree. Ownership is tracked by
/// <see cref="OwningUnitPath"/>: the deepest ancestor (or self) that carries a
/// <c>.filekeep</c>. Checkboxes are shown only when a node is owned by some unit.
/// </summary>
public sealed class VaultNodeViewModel : INotifyPropertyChanged
{
    private readonly IVaultTreeHost _host;
    private ObservableCollection<VaultNodeViewModel>? _children;
    private bool _childrenLoaded;
    private bool _isExpanded;
    private VaultDecision _decision = VaultDecision.Inherit;
    private string? _owningUnitPath;
    private bool _hasFileKeep;

    internal VaultNodeViewModel(IVaultTreeHost host, VaultNodeViewModel? parent, string fullPath, bool isDirectory)
    {
        _host = host;
        Parent = parent;
        Depth = parent is null ? 0 : parent.Depth + 1;
        FullPath = fullPath;
        IsDirectory = isDirectory;
        Name = Path.GetFileName(fullPath);
        if (string.IsNullOrEmpty(Name)) Name = fullPath;
        // No placeholder child. In flat-list mode the chevron is always shown for
        // directories and children are populated on first expand by the editor.
    }

    public VaultNodeViewModel? Parent { get; }
    public int Depth { get; }
    public string FullPath { get; }
    public string Name { get; }
    public bool IsDirectory { get; }
    public ObservableCollection<VaultNodeViewModel>? Children => _children;

    /// <summary>Set by the host as the tree loads / as units are authored or removed.</summary>
    internal string? OwningUnitPath
    {
        get => _owningUnitPath;
        set
        {
            if (string.Equals(_owningUnitPath, value, StringComparison.OrdinalIgnoreCase)) return;
            _owningUnitPath = value;
            OnPropertyChanged(nameof(AllowCheck));
            OnPropertyChanged(nameof(AllowCreateUnit));
            OnPropertyChanged(nameof(AllowDeleteUnit));
            OnPropertyChanged(nameof(IsUnitRoot));
            OnPropertyChanged(nameof(IsShadowedUnit));
            OnPropertyChanged(nameof(ShadowWarningText));
            OnPropertyChanged(nameof(ShowDeleteIdle));
            OnPropertyChanged(nameof(ShowDeleteArmed));
            OnPropertyChanged(nameof(IsChecked));
        }
    }

    /// <summary>Computed live: this unit's parent unit does not currently include this path — rules can't take effect.</summary>
    public bool IsOrphan
    {
        get
        {
            if (!_hasFileKeep) return false;
            if (Parent is null) return false; // top-level unit
            var parentNode = Parent;
            var parentUnit = parentNode._owningUnitPath;
            if (parentUnit is null) return false; // no parent unit — reachable at top
            // Effective inclusion of the parent node inside its own unit.
            for (var n = (VaultNodeViewModel?)parentNode; n is not null; n = n.Parent)
            {
                if (!string.Equals(n._owningUnitPath, parentUnit, StringComparison.OrdinalIgnoreCase))
                    break;
                if (n._decision == VaultDecision.Include) return false;
                if (n._decision == VaultDecision.Exclude) return true;
            }
            return true; // default: parent excludes unless explicitly included
        }
    }

    /// <summary>True when a <c>.filekeep</c> file exists in this directory on disk (effective OR shadowed).</summary>
    internal bool HasFileKeep
    {
        get => _hasFileKeep;
        set
        {
            if (_hasFileKeep == value) return;
            _hasFileKeep = value;
            OnPropertyChanged(nameof(IsUnitRoot));
            OnPropertyChanged(nameof(IsShadowedUnit));
            OnPropertyChanged(nameof(ShadowWarningText));
            OnPropertyChanged(nameof(AllowCreateUnit));
            OnPropertyChanged(nameof(AllowDeleteUnit));
            OnPropertyChanged(nameof(ShowDeleteIdle));
            OnPropertyChanged(nameof(ShowDeleteArmed));
        }
    }

    /// <summary>True when this directory itself carries the <c>.filekeep</c> and it is not orphaned.</summary>
    public bool IsUnitRoot => _hasFileKeep && !IsOrphan
        && _owningUnitPath is not null
        && string.Equals(_owningUnitPath, FullPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when this directory has a <c>.filekeep</c> but the parent unit does not include it —
    /// its rules can never take effect (a warning state).</summary>
    public bool IsShadowedUnit => _hasFileKeep && IsOrphan;

    /// <summary>Checkbox is shown for nodes governed by any unit (including orphan units — those still edit themselves,
    /// they just get a warning about the parent excluding them at backup time).</summary>
    public bool AllowCheck => _owningUnitPath is not null;

    /// <summary>"+ .filekeep" — allowed only when this directory has no <c>.filekeep</c> yet AND either it is
    /// not yet governed by any unit, or the owning unit currently INCLUDES this path (so nested rules can take effect).</summary>
    public bool AllowCreateUnit => IsDirectory && !_hasFileKeep && CanHostNewUnit();

    /// <summary>"× .filekeep" is shown for any directory that carries a <c>.filekeep</c> (real or orphan).</summary>
    public bool AllowDeleteUnit => IsDirectory && _hasFileKeep;

    private bool CanHostNewUnit()
    {
        if (_owningUnitPath is null) return true; // will create a top-level unit
        if (IsInsideOrphan()) return false;       // orphan chain — creating a child unit is pointless
        return EffectiveIncluded(this);         // parent unit must include this path
    }

    private bool IsInsideOrphan()
    {
        // Any ancestor unit-root that is currently orphan makes this subtree unreachable.
        for (var n = (VaultNodeViewModel?)this; n is not null; n = n.Parent)
            if (n._hasFileKeep && n.IsOrphan) return true;
        return false;
    }

    public void CreateUnitHere()
    {
        _host.ClearPendingDeletes(null);
        _host.CreateUnitAt(FullPath);
    }

    /// <summary>Two-arm delete: first call arms the confirm state; second call actually deletes.</summary>
    public void DeleteUnitHere()
    {
        if (!IsPendingDelete)
        {
            _host.ClearPendingDeletes(this);
            IsPendingDelete = true;
            return;
        }
        IsPendingDelete = false;
        _host.DeleteUnitAt(FullPath);
    }

    private bool _isPendingDelete;
    /// <summary>When true, the delete button shows a "Confirm?" state.</summary>
    public bool IsPendingDelete
    {
        get => _isPendingDelete;
        internal set
        {
            if (_isPendingDelete == value) return;
            _isPendingDelete = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowDeleteArmed));
            OnPropertyChanged(nameof(ShowDeleteIdle));
        }
    }

    public bool ShowDeleteIdle => AllowDeleteUnit && !_isPendingDelete;
    public bool ShowDeleteArmed => AllowDeleteUnit && _isPendingDelete;

    /// <summary>Tooltip shown on orphan <c>.filekeep</c> directories (rules can't take effect).</summary>
    public string? ShadowWarningText => IsShadowedUnit
        ? "Rules here have no effect — the parent unit does not include this folder. Include it in the parent, or remove this .filekeep."
        : null;

    /// <summary>Path relative to the OWNING unit (used to serialise into that unit's .filekeep).
    /// Empty when this node is the unit root; forward slashes.</summary>
    internal string UnitRelativePath
    {
        get
        {
            if (_owningUnitPath is null) return string.Empty;
            var rel = Path.GetRelativePath(_owningUnitPath, FullPath).Replace('\\', '/');
            return rel == "." ? string.Empty : rel;
        }
    }

    internal VaultDecision Decision
    {
        get => _decision;
        set
        {
            if (_decision == value) return;
            _decision = value;
            OnPropertyChanged(nameof(IsChecked));
            OnPropertyChanged(nameof(AllowCreateUnit));
            _host.MarkDirty(this);
        }
    }

    private bool _loading;

    public bool IsExpanded
    {
        get => _isExpanded;
        internal set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            OnPropertyChanged();
        }
    }

    public bool? IsChecked
    {
        get
        {
            // Cache guarded by the host's rules version — invalidated only when
            // some decision changes. Prevents the O(subtree) recompute from
            // firing on every binding read across a large expanded tree.
            var v = _host.RulesVersion;
            if (_cachedCheckedVersion == v) return _cachedChecked;
            _cachedChecked = ComputeCheckedState();
            _cachedCheckedVersion = v;
            return _cachedChecked;
        }
        set { if (AllowCheck) ApplyUserToggle(value ?? true); }
    }

    private long _cachedCheckedVersion = -1;
    private bool? _cachedChecked;

    private bool? ComputeCheckedState()
    {
        if (!AllowCheck) return false;
        var effective = EffectiveIncluded(this);
        if (!IsDirectory || !_childrenLoaded || _children is null)
            return effective;
        foreach (var d in EnumerateOwnedDescendants(this, _owningUnitPath!))
            if (EffectiveIncluded(d) != effective) return null;
        return effective;
    }

    private void ApplyUserToggle(bool include)
    {
        _decision = include ? VaultDecision.Include : VaultDecision.Exclude;
        // Clear per-node overrides among descendants that belong to the SAME unit
        // (nested-unit descendants have their own owning unit and must not be touched).
        if (IsDirectory && _childrenLoaded && _children is not null)
        {
            foreach (var d in EnumerateOwnedDescendants(this, _owningUnitPath!))
                d._decision = VaultDecision.Inherit;
        }
        // Fold to Inherit if the effective parent state already matches.
        if (EffectiveIncluded(FindOwnedAncestor()) == include)
            _decision = VaultDecision.Inherit;

        _host.MarkDirty(this);
        for (var n = (VaultNodeViewModel?)this; n is not null; n = n.Parent)
        {
            n.OnPropertyChanged(nameof(IsChecked));
            n.OnPropertyChanged(nameof(AllowCreateUnit));
        }
        foreach (var d in EnumerateOwnedDescendants(this, _owningUnitPath!))
        {
            d.OnPropertyChanged(nameof(IsChecked));
            d.OnPropertyChanged(nameof(AllowCreateUnit));
        }
        // Nested-unit roots below us are not in EnumerateOwnedDescendants, but their orphan
        // status depends on our decision — refresh their warning visuals.
        foreach (var d in EnumerateAllLoadedDescendants())
        {
            if (!d._hasFileKeep) continue;
            d.OnPropertyChanged(nameof(IsOrphan));
            d.OnPropertyChanged(nameof(IsUnitRoot));
            d.OnPropertyChanged(nameof(IsShadowedUnit));
            d.OnPropertyChanged(nameof(ShadowWarningText));
        }
    }

    /// <summary>Nearest ancestor sharing the same owning unit (used for inheritance).</summary>
    private VaultNodeViewModel? FindOwnedAncestor()
    {
        for (var n = Parent; n is not null; n = n.Parent)
        {
            if (!string.Equals(n._owningUnitPath, _owningUnitPath, StringComparison.OrdinalIgnoreCase))
                return null;
            return n;
        }
        return null;
    }

    private static bool EffectiveIncluded(VaultNodeViewModel? node)
    {
        // Walk up only within the same owning unit; excludes are default.
        var owner = node?._owningUnitPath;
        for (var n = node; n is not null; n = n.Parent)
        {
            if (!string.Equals(n._owningUnitPath, owner, StringComparison.OrdinalIgnoreCase))
                break;
            if (n._decision == VaultDecision.Include) return true;
            if (n._decision == VaultDecision.Exclude) return false;
        }
        return false;
    }

    private static IEnumerable<VaultNodeViewModel> EnumerateOwnedDescendants(VaultNodeViewModel node, string unitPath)
    {
        if (node._children is null) yield break;
        foreach (var c in node._children)
        {
            if (!string.Equals(c._owningUnitPath, unitPath, StringComparison.OrdinalIgnoreCase))
                continue; // stop at nested unit boundary
            yield return c;
            if (c.IsDirectory && c._childrenLoaded)
                foreach (var d in EnumerateOwnedDescendants(c, unitPath)) yield return d;
        }
    }

    /// <summary>Walk every loaded descendant regardless of owning unit.</summary>
    internal IEnumerable<VaultNodeViewModel> EnumerateAllLoadedDescendants()
    {
        if (_children is null) yield break;
        foreach (var c in _children)
        {
            yield return c;
            if (c.IsDirectory && c._childrenLoaded)
                foreach (var d in c.EnumerateAllLoadedDescendants()) yield return d;
        }
    }

    internal void EnsureChildrenLoaded()
    {
        // Sync fast path kept for RefreshChildren (already on UI thread after an
        // explicit user action); async path is preferred for the initial expand.
        if (_childrenLoaded || !IsDirectory) return;
        var (dirs, files) = ScanChildren(FullPath);
        PopulateChildren(dirs, files);
    }

    /// <summary>Async first-expand load: enumerate directory + file attributes on a
    /// worker thread, then swap the placeholder for real children on the UI thread.
    /// Keeps the UI responsive on directories with tens of thousands of entries.</summary>
    internal async Task EnsureChildrenLoadedAsync()
    {
        if (_childrenLoaded || _loading || !IsDirectory) return;
        _loading = true;
        try
        {
            var (dirs, files) = await Task.Run(() => ScanChildren(FullPath));
            PopulateChildren(dirs, files);
        }
        finally { _loading = false; }
    }

    private void PopulateChildren(string[] dirs, string[] files)
    {
        if (_childrenLoaded) return;
        _childrenLoaded = true;
        // Build the full child list first, then swap in one shot to avoid firing
        // one CollectionChanged per item.
        var list = new List<VaultNodeViewModel>(dirs.Length + files.Length);
        foreach (var d in dirs)
        {
            list.Add(new VaultNodeViewModel(_host, this, d, isDirectory: true)
            {
                HasFileKeep = _host.HasUnitFileAt(d),
                OwningUnitPath = _host.OwningUnitFor(d),
            });
        }
        foreach (var f in files)
        {
            list.Add(new VaultNodeViewModel(_host, this, f, isDirectory: false)
            {
                OwningUnitPath = _host.OwningUnitFor(f),
            });
        }
        _children = new ObservableCollection<VaultNodeViewModel>(list);
        OnPropertyChanged(nameof(Children));
        OnPropertyChanged(nameof(IsChecked));
    }

    private static (string[] Dirs, string[] Files) ScanChildren(string root)
    {
        string[] dirs, files;
        try
        {
            dirs = Directory.EnumerateDirectories(root)
                .Where(p => !IsHiddenOrSystem(p))
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            files = Directory.EnumerateFiles(root)
                .Where(p => !IsHiddenOrSystem(p) &&
                            !string.Equals(Path.GetFileName(p), FileKeepDocument.FileName, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (UnauthorizedAccessException) { return (Array.Empty<string>(), Array.Empty<string>()); }
        catch (IOException) { return (Array.Empty<string>(), Array.Empty<string>()); }
        return (dirs, files);
    }

    /// <summary>Re-scan this directory's contents from disk. Call from the editor which
    /// also updates the flat visible list.</summary>
    internal void ResetChildrenForReload()
    {
        if (!IsDirectory) return;
        _childrenLoaded = false;
        _children = null;
    }

    /// <summary>Walks this and every loaded descendant, refreshing ownership from the host.
    /// Called when a unit is created or deleted in this subtree.</summary>
    internal void RefreshOwnershipRecursive()
    {
        HasFileKeep = _host.HasUnitFileAt(FullPath);
        OwningUnitPath = _host.OwningUnitFor(FullPath);
        // IsOrphan is computed live from parent-unit decisions; nothing to set here.
        OnPropertyChanged(nameof(IsOrphan));
        OnPropertyChanged(nameof(IsUnitRoot));
        OnPropertyChanged(nameof(IsShadowedUnit));
        OnPropertyChanged(nameof(ShadowWarningText));
        if (_children is null) return;
        foreach (var c in _children)
            c.RefreshOwnershipRecursive();
    }

    private static bool IsHiddenOrSystem(string path)
    {
        try
        {
            var attrs = File.GetAttributes(path);
            return attrs.HasFlag(FileAttributes.Hidden) || attrs.HasFlag(FileAttributes.System);
        }
        catch { return false; }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
