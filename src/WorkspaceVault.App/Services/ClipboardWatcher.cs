using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using WorkspaceVault.Core.Clipboard;

namespace WorkspaceVault.App.Services;

/// <summary>
/// Watches the OS clipboard for changes and writes new payloads to the
/// <see cref="ClipStore"/> as files. On Windows a cheap sequence-number
/// check short-circuits the poll when nothing has changed, so the watcher
/// stays lightweight over long-running sessions.
/// </summary>
public sealed class ClipboardWatcher : IDisposable
{
    private static readonly DataFormat<byte[]> HtmlWindows =
        DataFormat.CreateBytesPlatformFormat("HTML Format");
    private static readonly DataFormat<byte[]> HtmlMime =
        DataFormat.CreateBytesPlatformFormat("text/html");

    private readonly IClipboard _clipboard;
    private readonly ClipStore _store;
    private readonly DispatcherTimer _timer;
    private byte[] _lastHash = Array.Empty<byte>();
    private uint _lastSequence;
    private bool _polling;
    private bool _primed;

    public ClipboardWatcher(IClipboard clipboard, ClipStore store)
    {
        _clipboard = clipboard;
        _store = store;
        _timer = new DispatcherTimer(
            TimeSpan.FromSeconds(1), DispatcherPriority.Background, OnTick);
    }

    public bool IsRunning => _timer.IsEnabled;

    /// <summary>Fired on the UI thread when a new item was written to disk.</summary>
    public event Action<ClipItem>? ItemSaved;

    public void Start() => _timer.Start();
    public void Stop() => _timer.Stop();
    public void Dispose() => _timer.Stop();

    private async void OnTick(object? sender, EventArgs e)
    {
        if (_polling) return;
        _polling = true;
        try
        {
            // Fast path on Windows: the sequence number is bumped by the OS
            // only when clipboard contents change, so we skip the payload
            // read entirely (and its allocations) when nothing has happened.
            if (OperatingSystem.IsWindows())
            {
                var seq = GetClipboardSequenceNumber();
                if (seq == _lastSequence) return;
                _lastSequence = seq;
            }
            await PollAsync();
        }
        catch { /* clipboard access can transiently fail; ignore */ }
        finally { _polling = false; }
    }

    private async Task PollAsync()
    {
        var (payload, kind) = await ReadCurrentAsync();
        if (payload is null) return;

        var hash = HashWithKind(kind, payload);
        if (hash.AsSpan().SequenceEqual(_lastHash))
            return;

        _lastHash = hash;

        // First non-empty read after startup: prime dedup, don't save
        // (avoids capturing a random clipboard leftover from before the app started).
        if (!_primed)
        {
            _primed = true;
            return;
        }

        var item = _store.Save(payload, kind, DateTime.UtcNow);
        _store.PruneAutoSave();
        ItemSaved?.Invoke(item);
    }

    private async Task<(byte[]? payload, ClipKind kind)> ReadCurrentAsync()
    {
        // Priority: files > image > html > text

        try
        {
            var files = await _clipboard.TryGetFilesAsync();
            if (files is not null)
            {
                var paths = files
                    .Select(f => f.TryGetLocalPath())
                    .Where(p => !string.IsNullOrEmpty(p))
                    .Cast<string>()
                    .ToArray();
                if (paths.Length > 0)
                    return (Encoding.UTF8.GetBytes(string.Join("\n", paths)), ClipKind.FileList);
            }
        }
        catch { }

        try
        {
            var bmp = await _clipboard.TryGetBitmapAsync();
            if (bmp is not null)
            {
                using var ms = new MemoryStream();
#pragma warning disable CS0618
                bmp.Save(ms);
#pragma warning restore CS0618
                return (ms.ToArray(), ClipKind.Image);
            }
        }
        catch { }

        foreach (var fmt in new[] { HtmlWindows, HtmlMime })
        {
            try
            {
                var bytes = await _clipboard.TryGetValueAsync(fmt);
                if (bytes is { Length: > 0 })
                {
                    var stripped = StripCfHtmlHeader(bytes);
                    if (stripped.Length > 0)
                        return (stripped, ClipKind.Html);
                }
            }
            catch { }
        }

        try
        {
            var text = await _clipboard.TryGetTextAsync();
            if (!string.IsNullOrEmpty(text))
                return (Encoding.UTF8.GetBytes(text), ClipKind.Text);
        }
        catch { }

        return (null, ClipKind.Unknown);
    }

    private static byte[] HashWithKind(ClipKind kind, byte[] payload)
    {
        // Feed the kind byte + payload into SHA-256 incrementally so we never
        // allocate a copy the size of the payload (which for images can be
        // several MB on every tick).
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> prefix = stackalloc byte[1] { (byte)kind };
        hasher.AppendData(prefix);
        hasher.AppendData(payload);
        return hasher.GetHashAndReset();
    }

    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    /// <summary>
    /// Windows CF_HTML ships UTF-8 bytes prefixed with an ASCII header of key:value lines
    /// (Version, StartHTML, EndHTML, StartFragment, EndFragment, ...). We keep only the
    /// fragment between StartFragment and EndFragment; if no header is present, we return
    /// the bytes unchanged.
    /// </summary>
    private static byte[] StripCfHtmlHeader(byte[] bytes)
    {
        // Peek the first line as ASCII; if it doesn't start with "Version:", assume no header.
        if (bytes.Length < 8 || !StartsWithAscii(bytes, "Version:"))
            return bytes;

        var header = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 1024));
        var start = ParseOffset(header, "StartFragment:");
        var end = ParseOffset(header, "EndFragment:");
        if (start > 0 && end > start && end <= bytes.Length)
        {
            var len = end - start;
            var slice = new byte[len];
            Buffer.BlockCopy(bytes, start, slice, 0, len);
            return slice;
        }
        return bytes;
    }

    private static bool StartsWithAscii(byte[] bytes, string prefix)
    {
        if (bytes.Length < prefix.Length) return false;
        for (var i = 0; i < prefix.Length; i++)
            if (bytes[i] != (byte)prefix[i]) return false;
        return true;
    }

    private static int ParseOffset(string header, string key)
    {
        var idx = header.IndexOf(key, StringComparison.Ordinal);
        if (idx < 0) return -1;
        var start = idx + key.Length;
        var end = start;
        while (end < header.Length && char.IsDigit(header[end])) end++;
        return end > start && int.TryParse(header.AsSpan(start, end - start), out var value) ? value : -1;
    }
}
