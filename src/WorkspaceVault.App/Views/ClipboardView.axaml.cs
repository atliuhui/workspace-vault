using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using WorkspaceVault.App.ViewModels;

namespace WorkspaceVault.App.Views;

public partial class ClipboardView : UserControl
{
    public ClipboardView()
    {
        InitializeComponent();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private ClipboardViewModel? Vm => DataContext as ClipboardViewModel;

    private void OnPauseClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is null) return;
        Vm.IsPaused = !Vm.IsPaused;
        // Watcher itself is toggled by App via a shared reference.
        App.ToggleClipboardWatcher(!Vm.IsPaused);
    }

    private void OnOpenFolderClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is null) return;
        try { Process.Start(new ProcessStartInfo(Vm.AutoSavePath) { UseShellExecute = true }); }
        catch { }
    }

    private static ClipCardViewModel? CardFrom(object? sender)
        => (sender as Control)?.DataContext as ClipCardViewModel;

    private void OnPinClick(object? sender, RoutedEventArgs e) => CardFrom(sender)?.TogglePin();
    private void OnCopyClick(object? sender, RoutedEventArgs e) => CardFrom(sender)?.CopyBack();
    private void OnRevealClick(object? sender, RoutedEventArgs e) => CardFrom(sender)?.Reveal();

    private void OnDeleteClick(object? sender, RoutedEventArgs e)
    {
        var card = CardFrom(sender);
        if (card is null || Vm is null) return;
        if (!card.IsPendingDelete)
        {
            // First click: arm and clear armed state on siblings.
            foreach (var other in Vm.Items)
                if (!ReferenceEquals(other, card)) other.IsPendingDelete = false;
            card.IsPendingDelete = true;
            return;
        }
        // Second click: confirm.
        card.IsPendingDelete = false;
        card.Delete();
    }
}
