namespace WorkspaceVault.App.ViewModels;

/// <summary>
/// Contract implemented by <see cref="VaultSourceEditorViewModel"/> — the single host
/// for a source's unified tree. Nodes call back into the host to look up their owning
/// unit and to author/remove <c>.filekeep</c> files.
/// </summary>
internal interface IVaultTreeHost
{
    /// <summary>Absolute path of the source (root of the tree).</summary>
    string RootPath { get; }

    /// <summary>Monotonically increases whenever any rule that could affect a node's
    /// <c>IsChecked</c> computation changes (decision toggle, unit created/deleted,
    /// rules re-applied). Nodes use it to invalidate their cached check-state
    /// without walking the tree on every binding read.</summary>
    long RulesVersion { get; }

    /// <summary>Returns the deepest unit path that owns <paramref name="fullPath"/> (self or ancestor), or <c>null</c>.
    /// Nested units are legitimate — they govern their subtree.</summary>
    string? OwningUnitFor(string fullPath);

    /// <summary>True when a <c>.filekeep</c> file exists at <paramref name="fullPath"/> on disk.</summary>
    bool HasUnitFileAt(string fullPath);

    /// <summary>True when this nested unit is orphaned — the parent unit's rules do not include this path,
    /// so its own rules can never take effect. Orphan units are shown as a warning and their rules are not applied.</summary>
    bool IsOrphanUnit(string unitPath);

    /// <summary>Marks the given node's owning unit dirty for save.</summary>
    void MarkDirty(VaultNodeViewModel node);

    /// <summary>Clears any pending-delete state on other nodes (single-arm behaviour).</summary>
    void ClearPendingDeletes(VaultNodeViewModel? except);

    /// <summary>Reapplies every unit's rules that could touch the given subtree (governing ancestor unit + any nested units).</summary>
    void ReapplyRulesUnder(string fullPath);

    /// <summary>Creates a <c>.filekeep</c> at <paramref name="fullPath"/> and refreshes ownership in that subtree.</summary>
    void CreateUnitAt(string fullPath);

    /// <summary>Deletes the <c>.filekeep</c> at <paramref name="fullPath"/> and refreshes ownership in that subtree.</summary>
    void DeleteUnitAt(string fullPath);
}
