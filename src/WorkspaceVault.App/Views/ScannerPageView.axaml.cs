using Avalonia;
using Avalonia.Controls;

namespace WorkspaceVault.App.Views;

public partial class ScannerPageView : UserControl
{
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<ScannerPageView, string>(nameof(Title), string.Empty);

    public static readonly StyledProperty<string> DescriptionProperty =
        AvaloniaProperty.Register<ScannerPageView, string>(nameof(Description), string.Empty);

    public static readonly StyledProperty<string> OutputPathProperty =
        AvaloniaProperty.Register<ScannerPageView, string>(nameof(OutputPath), string.Empty);

    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Description
    {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public string OutputPath
    {
        get => GetValue(OutputPathProperty);
        set => SetValue(OutputPathProperty, value);
    }

    public ScannerPageView()
    {
        InitializeComponent();
    }
}
