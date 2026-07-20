using Avalonia.Controls;
using Avalonia.Input;
using FluentAvalonia.UI.Controls;

namespace WorkspaceVault.App.Views;

/// <summary>
/// Small helpers for text/path input dialogs. Uses <see cref="FAContentDialog"/>
/// instead of Avalonia's StorageProvider folder picker, which crashes on the
/// build we target.
/// </summary>
internal static class DialogHelpers
{
    public static async Task<string?> PromptForPathAsync(
        string title,
        string description,
        string primaryButton = "Add",
        string placeholder = @"e.g. C:\path\to\folder",
        string? initialValue = null)
    {
        var input = new TextBox
        {
            PlaceholderText = placeholder,
            MinWidth = 480,
            Text = initialValue ?? string.Empty,
        };
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = description,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Opacity = 0.8,
        });
        panel.Children.Add(input);

        var dialog = new FAContentDialog
        {
            Title = title,
            Content = panel,
            PrimaryButtonText = primaryButton,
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

    /// <summary>Prompt for a required name and an optional command / executable
    /// path. Used by command-based scanners (pip, npm, …) where the entry key
    /// is a friendly name and the command is looked up on PATH by default.</summary>
    public static async Task<(string Name, string? Command)?> PromptForNamedCommandAsync(
        string title,
        string description,
        string namePlaceholder = "e.g. SystemPython",
        string commandPlaceholder = @"blank = auto (python on PATH)",
        string primaryButton = "Add")
    {
        var nameBox = new TextBox { PlaceholderText = namePlaceholder, MinWidth = 480 };
        var commandBox  = new TextBox { PlaceholderText = commandPlaceholder,  MinWidth = 480 };

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock
        {
            Text = description,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            Opacity = 0.8,
        });
        panel.Children.Add(new TextBlock { Text = "Name", FontSize = 12, Opacity = 0.7 });
        panel.Children.Add(nameBox);
        panel.Children.Add(new TextBlock { Text = "Command (optional)", FontSize = 12, Opacity = 0.7, Margin = new Avalonia.Thickness(0, 6, 0, 0) });
        panel.Children.Add(commandBox);

        var dialog = new FAContentDialog
        {
            Title = title,
            Content = panel,
            PrimaryButtonText = primaryButton,
            CloseButtonText = "Cancel",
            DefaultButton = FAContentDialogButton.Primary,
        };
        void submitOnEnter(object? _, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) dialog.Hide(FAContentDialogResult.Primary);
        }
        nameBox.KeyDown += submitOnEnter;
        commandBox.KeyDown  += submitOnEnter;
        nameBox.AttachedToVisualTree += (_, _) => nameBox.Focus();

        var result = await dialog.ShowAsync();
        if (result != FAContentDialogResult.Primary) return null;
        var name = nameBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return null;
        var command = commandBox.Text?.Trim();
        return (name!, string.IsNullOrWhiteSpace(command) ? null : command);
    }
}
