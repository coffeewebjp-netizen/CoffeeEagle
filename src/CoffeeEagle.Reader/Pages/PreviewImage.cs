using CoffeeEagle.Reader.Services;

namespace CoffeeEagle.Reader.Pages;

// A reused CollectionView cell can change identity while a frame is being
// decoded. Never let a completion paint over the next binding.
internal sealed class PreviewImage : Image
{
    private CancellationTokenSource? _request;
    private PreviewArtwork? _art;
    private Func<PreviewArtwork?>? _lookup;

    public PreviewImage()
    {
        Loaded += (_, _) => Start();
        Unloaded += (_, _) => Cancel();
    }

    public void Show(PreviewArtwork? artwork)
    {
        if (artwork == _art && _lookup is null) return;
        Cancel();
        _art = artwork;
        _lookup = null;
        var source = artwork?.VideoFrame == true ? "ce_video.png" : artwork?.Source;
        Aspect = source is "ce_library.png" or "ce_video.png" ? Aspect.Center : Aspect.AspectFill;
        Source = artwork?.Content is { } bytes ? FromBytes(bytes)
            : source is null ? null : ImageSource.FromFile(source);
        Start();
    }

    public void ShowDeferred(PreviewArtwork placeholder, Func<PreviewArtwork?> lookup)
    {
        ShowShelf(ImageSource.FromFile(placeholder.Source),
            placeholder.Source == "ce_wave.png" ? Aspect.AspectFill : Aspect.Center, lookup);
    }

    public void ShowShelf(ImageSource? source, Aspect aspect, Func<PreviewArtwork?>? lookup = null)
    {
        Cancel();
        _art = null;
        _lookup = lookup;
        Aspect = aspect;
        Source = source;
        Start();
    }

    private static ImageSource FromBytes(byte[] bytes) =>
        ImageSource.FromStream(() => new MemoryStream(bytes, writable: false));

    private void Cancel()
    {
        var prior = _request;
        _request = null;
        prior?.Cancel();
    }

    private async void Start()
    {
        if (!IsLoaded || _request is not null || (_art?.VideoFrame != true && _lookup is null)) return;
        using var request = _request = new CancellationTokenSource();
        try
        {
            var art = _lookup is { } lookup ? await Task.Run(lookup, request.Token) : _art;
            if (request.IsCancellationRequested || _request != request || art is null) return;
            if (!art.VideoFrame)
            {
                Show(art);
                return;
            }
            var bytes = await VideoCover.ReadAsync(art.Source, request.Token);
            if (bytes is null || request.IsCancellationRequested || _request != request) return;
            Aspect = Aspect.AspectFill;
            Source = FromBytes(bytes);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception)
        {
            // Unsupported/corrupt media or a browsing file evicted after lookup.
            // The generic icon is already in place.
        }
        finally
        {
            if (_request == request) _request = null;
        }
    }
}
