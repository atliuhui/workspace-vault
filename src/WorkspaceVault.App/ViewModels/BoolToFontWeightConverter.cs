using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using FluentIcons.Common;

namespace WorkspaceVault.App.ViewModels;

/// <summary>Bool → FontWeight (true=SemiBold) for highlighting unit-root nodes.</summary>
public sealed class BoolToFontWeightConverter : IValueConverter
{
    public static readonly BoolToFontWeightConverter Instance = new();
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? FontWeight.SemiBold : FontWeight.Normal;
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Bool → FluentIcons IconVariant (true=Filled) for highlighting unit-root nodes.</summary>
public sealed class BoolToIconVariantConverter : IValueConverter
{
    public static readonly BoolToIconVariantConverter Instance = new();
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? IconVariant.Filled : IconVariant.Regular;
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Bool → Brush: accent when true, unset (null) so the default text/icon foreground applies.</summary>
public sealed class BoolToBrushConverter : IValueConverter
{
    public static readonly BoolToBrushConverter Instance = new();
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not true) return AvaloniaProperty.UnsetValue;
        if (Avalonia.Application.Current is { } app
            && app.Resources.TryGetResource("AccentTextFillColorPrimaryBrush", app.ActualThemeVariant, out var brush))
            return brush;
        return AvaloniaProperty.UnsetValue;
    }
    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

