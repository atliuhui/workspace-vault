using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using FluentAvalonia.UI.Controls;
using WorkspaceVault.App.ViewModels;
using WorkspaceVault.Core.Logging;

namespace WorkspaceVault.App.Views;

public partial class VaultsView : UserControl
{
    private readonly VaultsViewModel _vm = new();

    public VaultsView()
    {
        AppLog.Debug("VaultsView", "ctor: InitializeComponent");
        InitializeComponent();
        DataContext = _vm;
        try
        {
            _vm.LoadConfig();
            AppLog.Info("VaultsView", $"ctor: LoadConfig done. Sources={_vm.Sources.Count}");
        }
        catch (Exception ex) { AppLog.Error("VaultsView", "ctor: LoadConfig failed", ex); throw; }
    }

    private async void OnChevronClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control c || c.DataContext is not VaultNodeViewModel node) return;
        if (_vm.SelectedEditor is not { } ed) return;
        try { await ed.ToggleExpandAsync(node); }
        catch (Exception ex) { AppLog.Error("VaultsView", "OnChevronClick", ex); throw; }
    }

    private void OnCreateUnitClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control c && c.DataContext is VaultNodeViewModel node)
        {
            AppLog.Info("VaultsView", $"CreateUnit at {node.FullPath}");
            try { node.CreateUnitHere(); }
            catch (Exception ex) { AppLog.Error("VaultsView", "OnCreateUnitClick", ex); throw; }
        }
    }

    private void OnDeleteUnitClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control c || c.DataContext is not VaultNodeViewModel node) return;
        try { node.DeleteUnitHere(); }
        catch (Exception ex) { AppLog.Error("VaultsView", "OnDeleteUnitClick", ex); throw; }
    }

    private async void OnRefreshFolderClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control c || c.DataContext is not VaultNodeViewModel node) return;
        if (_vm.SelectedEditor is not { } ed) return;
        try { await ed.RefreshFlatSubtreeAsync(node); }
        catch (Exception ex) { AppLog.Error("VaultsView", "OnRefreshFolderClick", ex); throw; }
    }

    private async void OnAddSourceClick(object? sender, RoutedEventArgs e)
    {
        AppLog.Info("VaultsView", "AddSource clicked");
        try
        {
            var picked = await PromptForPathAsync(
                "Add source folder",
                "Enter the absolute path of a directory to use as a source.");
            AppLog.Debug("VaultsView", $"AddSource picked={picked ?? "<null>"}");
            if (string.IsNullOrWhiteSpace(picked)) return;
            if (!Directory.Exists(picked))
            {
                _vm.StatusText = $"Directory not found: {picked}";
                return;
            }
            var s = _vm.AddAdHocSource(picked);
            _vm.SelectedSource = s;
            AppLog.Info("VaultsView", $"AddSource added '{s.Name}'");
        }
        catch (Exception ex) { AppLog.Error("VaultsView", "OnAddSourceClick", ex); throw; }
    }

    private void OnRemoveSourceClick(object? sender, RoutedEventArgs e)
    {
        if (_vm.SelectedSource is not { } s) return;
        AppLog.Info("VaultsView", $"RemoveSource {s.Path}");
        try { _vm.RemoveSource(s); }
        catch (Exception ex) { AppLog.Error("VaultsView", "OnRemoveSourceClick", ex); throw; }
    }

    private void OnReloadClick(object? sender, RoutedEventArgs e)
    {
        AppLog.Info("VaultsView", "Reload clicked");
        try { _vm.LoadConfig(); }
        catch (Exception ex) { AppLog.Error("VaultsView", "OnReloadClick", ex); throw; }
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        // Retained as a no-op safety net; UI no longer surfaces a Save button.
        AppLog.Debug("VaultsView", "Save clicked (no-op — auto-save is on)");
        try { if (_vm.SelectedEditor is { } ed) await ed.SaveAsync(); }
        catch (Exception ex) { AppLog.Error("VaultsView", "OnSaveClick", ex); throw; }
    }

    private void OnRevealSourceClick(object? sender, RoutedEventArgs e)
    {
        if (_vm.SelectedSource is not { } s) return;
        try { Process.Start(new ProcessStartInfo(s.ExpandedPath) { UseShellExecute = true }); }
        catch (Exception ex) { AppLog.Warn("VaultsView", "Reveal failed", ex); }
    }

    private void OnRevealSourceItemClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not VaultSourceViewModel s) return;
        try { Process.Start(new ProcessStartInfo(s.ExpandedPath) { UseShellExecute = true }); }
        catch (Exception ex) { AppLog.Warn("VaultsView", "RevealItem failed", ex); }
    }

    private void OnRemoveSourceItemClick(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not VaultSourceViewModel s) return;
        try
        {
            if (!s.IsPendingDelete)
            {
                // Arm this row; clear pending state on all other rows so only one is armed at a time.
                foreach (var other in _vm.Sources)
                    if (!ReferenceEquals(other, s) && other.IsPendingDelete)
                        other.IsPendingDelete = false;
                s.IsPendingDelete = true;
                return;
            }
            s.IsPendingDelete = false;
            _vm.RemoveSource(s);
        }
        catch (Exception ex) { AppLog.Error("VaultsView", "OnRemoveSourceItemClick", ex); throw; }
    }
    /// <summary>
    /// Prompts the user for a folder path via a ContentDialog. Avoids the Avalonia
    /// StorageProvider folder picker which crashes on this Avalonia build.
    /// </summary>
    private async Task<string?> PromptForPathAsync(string title, string description, string? initialValue = null)
    {
        var input = new TextBox
        {
            PlaceholderText = @"e.g. C:\path\to\folder",
            MinWidth = 480,
            Text = initialValue ?? string.Empty,
        };
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = description, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Opacity = 0.8 });
        panel.Children.Add(input);

        var dialog = new FAContentDialog
        {
            Title = title,
            Content = panel,
            PrimaryButtonText = "Add",
            CloseButtonText = "Cancel",
            DefaultButton = FAContentDialogButton.Primary,
        };
        input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) dialog.Hide(FAContentDialogResult.Primary);
        };
        input.AttachedToVisualTree += (_, _) => input.Focus();

        var result = await dialog.ShowAsync();
        if (result != FAContentDialogResult.Primary) return null;
        var text = input.Text?.Trim();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
