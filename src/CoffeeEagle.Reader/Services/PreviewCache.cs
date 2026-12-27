namespace CoffeeEagle.Reader.Services;

// Temporary preview bytes only. No copy of a movie and no additional disk cache.
internal sealed class PreviewCache(int maxBytes)
{
    private readonly Dictionary<string, byte[]> _entries = new(StringComparer.Ordinal);
    private readonly Queue<string> _order = [];
    private int _bytes;
    private readonly SemaphoreSlim _decoder = new(1, 1);

    public byte[]? Find(string key)
    {
        lock (_entries) return _entries.GetValueOrDefault(key);
    }

    public void Remember(string key, byte[] data)
    {
        if (data.Length == 0 || data.Length > maxBytes) return;
        lock (_entries)
        {
            if (_entries.ContainsKey(key)) return;
            while (_bytes + data.Length > maxBytes || _entries.Count >= 96)
            {
                var first = _order.Dequeue();
                _bytes -= _entries[first].Length;
                _entries.Remove(first);
            }
            _entries.Add(key, data);
            _order.Enqueue(key);
            _bytes += data.Length;
        }
    }

    // One decoder per cache. Recheck after queuing so rows referencing the
    // same movie share a frame. Recycled rows drop out before doing work.
    public async Task<byte[]?> FrameAsync(string key, Func<string, byte[]?> decode, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Find(key) is { } hit) return hit;
        await _decoder.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (Find(key) is { } ready) return ready;
            var bytes = await Task.Run(() => decode(key), token).ConfigureAwait(false);
            if (bytes is not null) Remember(key, bytes);
            return bytes;
        }
        finally { _decoder.Release(); }
    }
}

// Document providers may return non-seekable streams. Mirror the first
// sequential read only, up to 2 MiB, and never publish a partial image.
internal sealed class ShelfThumbnailStream(Stream source, Action<byte[]> complete) : Stream
{
    private MemoryStream? _copy = new();
    private const int Limit = 2 * 1024 * 1024;

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = source.Read(buffer, offset, count);
        if (count > 0) Observe(buffer.AsSpan(offset, read));
        return read;
    }

    public override int Read(Span<byte> buffer)
    {
        var read = source.Read(buffer);
        if (buffer.Length > 0) Observe(buffer[..read]);
        return read;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
    {
        var read = await source.ReadAsync(buffer, token).ConfigureAwait(false);
        if (buffer.Length > 0) Observe(buffer.Span[..read]);
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) =>
        ReadAsync(buffer.AsMemory(offset, count), token).AsTask();

    private void Observe(ReadOnlySpan<byte> data)
    {
        if (_copy is not { } copy) return;
        if (copy.Length + data.Length > Limit) { Stop(); return; }
        if (!data.IsEmpty) { copy.Write(data); return; }
        if (copy.Length > 0) complete(copy.ToArray());
        Stop();
    }

    private void Stop()
    {
        _copy?.Dispose();
        _copy = null;
    }

    public override bool CanRead => source.CanRead;
    public override bool CanSeek => source.CanSeek;
    public override bool CanWrite => false;
    public override long Length => source.Length;
    public override long Position
    {
        get => source.Position;
        set { if (_copy?.Length != value) Stop(); source.Position = value; }
    }
    public override long Seek(long offset, SeekOrigin origin)
    {
        var position = source.Seek(offset, origin);
        if (_copy?.Length != position) Stop();
        return position;
    }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override void Flush() { }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { Stop(); source.Dispose(); }
        base.Dispose(disposing);
    }
}
