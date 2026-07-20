using System.Globalization;
using Avalonia.Data.Converters;

namespace WorkspaceVault.App.Converters;

/// <summary>
/// Converts a tree-depth <see cref="int"/> to a pixel width used as a leading indent
/// in flat-list rows. Optional <see cref="IValueConverter"/> parameter overrides the
/// per-level pixel unit (default 16).
/// </summary>
public sealed class DepthToWidthConverter : IValueConverter
{
    public static readonly DepthToWidthConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        int depth = value switch
        {
            int i => i,
            long l => (int)l,
            _ => 0,
        };
        double unit = 16;
        if (parameter is string s && double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var u))
            unit = u;
        return (double)(depth * unit);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
