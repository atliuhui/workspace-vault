using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using FluentIcons.Avalonia.Fluent;
using FluentIcons.Common;

namespace WorkspaceVault.App;

public static class IconRenderer
{
    public static WindowIcon RenderSymbol(Symbol symbol, IconVariant variant, int size)
    {
        var icon = new SymbolIcon
        {
            Symbol = symbol,
            IconVariant = variant,
            FontSize = size,
        };
        icon.Measure(new Size(size, size));
        icon.Arrange(new Rect(0, 0, size, size));
        icon.UpdateLayout();

        var rtb = new RenderTargetBitmap(new PixelSize(size, size), new Vector(96, 96));
        rtb.Render(icon);

        using var ms = new MemoryStream();
#pragma warning disable CS0618 // Bitmap.Save(Stream) still works fine for our tiny icon
        rtb.Save(ms);
#pragma warning restore CS0618
        ms.Position = 0;
        return new WindowIcon(ms);
    }
}
