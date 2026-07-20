using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using WorkspaceVault.Core.Clipboard;

namespace WorkspaceVault.App.ViewModels;

public sealed class ClipboardViewModel : INotifyPropertyChanged
{
    private readonly ClipStore _store;
    private readonly IClipboard _clipboard;
    private bool _isPaused;

    public ClipboardViewModel(ClipStore store, IClipboard clipboard)
    {
        _store = store;
        _clipboard = clipboard;
        Items = new ObservableCollection<ClipCardViewModel>();
        Reload();
    }

    public ObservableCollection<ClipCardViewModel> Items { get; }

    public bool IsPaused
    {
        get => _isPaused;
        set { if (_isPaused != value) { _isPaused = value; OnChanged(); OnChanged(nameof(PauseButtonText)); OnChanged(nameof(WatcherStatusText)); } }
    }

    public string PauseButtonText => IsPaused ? "Resume watcher" : "Pause watcher";
    public string WatcherStatusText => IsPaused ? "Paused" : "Watching";
    public string AutoSavePath => _store.AutoSavePath;

    /// <summary>Reload all cards from disk (call after external changes).</summary>
    public void Reload()
    {
        foreach (var old in Items) old.Dispose();
        Items.Clear();
        foreach (var item in _store.Enumerate())
            Items.Add(new ClipCardViewModel(item, this));
    }

    /// <summary>Called by the watcher when a new item was saved. Runs on UI thread.</summary>
    public void OnItemSaved(ClipItem item)
    {
        Items.Insert(0, new ClipCardViewModel(item, this));
        TrimVisibleAutoSaveOverflow();
    }

    // ---- card actions (called from ClipCardViewModel) ----

    internal void Delete(ClipCardViewModel card)
    {
        _store.Delete(card.Item);
        Items.Remove(card);
        card.Dispose();
    }

    internal void TogglePin(ClipCardViewModel card)
    {
        var updated = card.Item.IsPinned ? _store.Unpin(card.Item) : _store.Pin(card.Item);
        card.UpdateItem(updated);
    }

    internal async Task CopyBackAsync(ClipCardViewModel card)
    {
        try
        {
            var item = card.Item;
            if (item.Kind is ClipKind.Text or ClipKind.Html or ClipKind.FileList)
            {
                var text = await File.ReadAllTextAsync(item.FilePath, Encoding.UTF8);
                await _clipboard.SetTextAsync(text);
            }
            else if (item.Kind == ClipKind.Image)
            {
                await using var fs = File.OpenRead(item.FilePath);
                var bmp = new Bitmap(fs);
                await _clipboard.SetBitmapAsync(bmp);
            }
        }
        catch { /* best-effort */ }
    }

    internal void Reveal(ClipCardViewModel card)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start("explorer.exe", $"/select,\"{card.Item.FilePath}\"");
            else if (OperatingSystem.IsMacOS())
                Process.Start("open", $"-R \"{card.Item.FilePath}\"");
            else
                Process.Start("xdg-open", $"\"{Path.GetDirectoryName(card.Item.FilePath)}\"");
        }
        catch { }
    }

    private void TrimVisibleAutoSaveOverflow()
    {
        var extra = Items.Count(c => !c.IsPinned) - _store.MaxAutoSave;
        if (extra <= 0) return;
        // Oldest AutoSave items sit at the bottom of the (newest-first) list.
        for (var i = Items.Count - 1; i >= 0 && extra > 0; i--)
        {
            if (!Items[i].IsPinned)
            {
                var evicted = Items[i];
                Items.RemoveAt(i);
                evicted.Dispose();
                extra--;
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class ClipCardViewModel : INotifyPropertyChanged, IDisposable
{
    private const int ThumbnailHeight = 64;
    private const int TextPreviewChars = 200;

    private readonly ClipboardViewModel _parent;
    private ClipItem _item;
    private Bitmap? _thumbnail;
    private string? _preview;
    private bool _previewLoaded;

    private bool _isPendingDelete;

    public bool IsPendingDelete
    {
        get => _isPendingDelete;
        set
        {
            if (_isPendingDelete == value) return;
            _isPendingDelete = value;
            OnChanged(nameof(IsPendingDelete));
            OnChanged(nameof(ShowDeleteIdle));
            OnChanged(nameof(ShowDeleteArmed));
        }
    }
    public bool ShowDeleteIdle => !_isPendingDelete;
    public bool ShowDeleteArmed => _isPendingDelete;

    public ClipCardViewModel(ClipItem item, ClipboardViewModel parent)
    {
        _item = item;
        _parent = parent;
        LoadThumbnailIfImage();
    }

    public ClipItem Item => _item;
    public string TimestampDisplay =>
        _item.TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff");
    public string KindDisplay => _item.Kind.DisplayName();
    public string SizeDisplay => FormatBytes(_item.SizeBytes);
    public string HeadlineDisplay => $"{KindDisplay} · {SizeDisplay}";
    public bool IsPinned => _item.IsPinned;
    public bool HasThumbnail => _thumbnail is not null;
    public Bitmap? Thumbnail => _thumbnail;
    public string PinButtonText => IsPinned ? "Unpin" : "Pin";

    public string Preview
    {
        get
        {
            if (!_previewLoaded)
            {
                _previewLoaded = true;
                _preview = LoadPreview();
            }
            return _preview ?? string.Empty;
        }
    }

    internal void UpdateItem(ClipItem updated)
    {
        _item = updated;
        OnChanged(nameof(Item));
        OnChanged(nameof(IsPinned));
        OnChanged(nameof(PinButtonText));
    }

    public void Delete() => _parent.Delete(this);
    public void TogglePin() => _parent.TogglePin(this);
    public async void CopyBack() => await _parent.CopyBackAsync(this);
    public void Reveal() => _parent.Reveal(this);

    /// <summary>Release the decoded thumbnail's native pixel buffer. Called by
    /// <see cref="ClipboardViewModel"/> when the card leaves the visible list
    /// so long-running sessions don't accumulate unmanaged image memory.</summary>
    public void Dispose()
    {
        _thumbnail?.Dispose();
        _thumbnail = null;
    }

    private void LoadThumbnailIfImage()
    {
        if (_item.Kind != ClipKind.Image) return;
        try
        {
            using var stream = File.OpenRead(_item.FilePath);
            _thumbnail = Bitmap.DecodeToHeight(stream, ThumbnailHeight);
        }
        catch { _thumbnail = null; }
    }

    private string LoadPreview()
    {
        try
        {
            return _item.Kind switch
            {
                ClipKind.Text or ClipKind.Html or ClipKind.FileList => ReadHead(_item.FilePath),
                ClipKind.Image => "[image]",
                _ => string.Empty,
            };
        }
        catch { return string.Empty; }
    }

    private static string ReadHead(string path)
    {
        var buf = new char[TextPreviewChars];
        using var reader = new StreamReader(path, Encoding.UTF8);
        var n = reader.Read(buf, 0, buf.Length);
        var text = new string(buf, 0, n).Replace('\r', ' ').Replace('\n', ' ');
        return n >= buf.Length ? text + "…" : text;
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.#} KB";
        return $"{bytes / (1024.0 * 1024.0):0.##} MB";
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged(string name)
        => Dispatcher.UIThread.Post(() =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name)));
}
