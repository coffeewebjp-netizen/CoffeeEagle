using CoffeeEagle.Reader.Models;
using CoffeeEagle.Reader.Pages;

namespace CoffeeEagle.Reader.Services;

public sealed class EagleImageSourceService
{
    private readonly PreviewCache _displayed = new(8 * 1024 * 1024);
    private readonly AndroidDocumentTreeService _documents;
    private readonly GoogleDriveLibraryService _drive;
    private readonly PhoneFileCacheService _phoneCache;

    public Task<byte[]?> ReadLyricsAsync(EagleAsset asset, CancellationToken ct) =>
        new AudioLyricsService(_documents, _drive, _phoneCache).ReadAsync(asset, ct);

    public EagleImageSourceService(AndroidDocumentTreeService documents, GoogleDriveLibraryService drive, PhoneFileCacheService phoneCache)
    {
        _documents = documents;
        _drive = drive;
        _phoneCache = phoneCache;
    }

    public ImageSource? CreateThumbnailSource(EagleAsset asset)
    {
        var uri = asset.MediaKind == EagleAssetMediaKind.Image
            ? asset.ThumbnailUri ?? asset.FileUri
            : asset.ThumbnailUri;
        if (asset.MediaKind == EagleAssetMediaKind.Video && uri == asset.FileUri) return null;
        return CreateContentSource(asset, uri, thumbnail: true);
    }

    internal PreviewArtwork? FindLocalArtwork(EagleAsset asset) => PreviewArtwork.Resolve(asset, uri =>
    {
        try
        {
            if (_phoneCache.TryGetCachedPath(asset, uri, out var saved)) return saved;
            return GoogleDriveLibraryService.FindBrowsingCopy(asset, uri);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or UriFormatException)
        {
            // Android can reclaim temporary browsing files at any time.
            return null;
        }
    }, uri => _displayed.Find(PhoneFileCacheKey.RevisionFor(asset, uri)));

    // Opening the player must not fetch extra artwork from Drive when offline.
    public ImageSource? CreateCachedArtwork(EagleAsset asset)
    {
        if (string.IsNullOrWhiteSpace(asset.ThumbnailUri)) return null;
        try
        {
            return _phoneCache.TryGetCachedPath(asset, asset.ThumbnailUri, out var path)
                ? ImageSource.FromFile(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public async Task<string> GetPlaybackPathAsync(EagleAsset asset, CancellationToken cancellationToken = default)
    {
        var uri = asset.FileUri ?? asset.ThumbnailUri;
        if (string.IsNullOrWhiteSpace(uri))
        {
            throw new InvalidOperationException("開けるファイルがありません。");
        }

        if (_phoneCache.TryGetCachedPath(asset, uri, out var cachedPath)) return cachedPath;

        if (GoogleDriveLibraryService.IsDriveFileUri(uri))
        {
            return await _drive.GetCachedFilePathAsync(uri, PhoneFileCacheService.RevisionFor(asset, uri), cancellationToken);
        }

        if (Uri.TryCreate(uri, UriKind.Absolute, out var localUri) && localUri.IsFile) return localUri.LocalPath;
        return uri;
    }

    public async Task PreloadAsync(EagleAsset asset, CancellationToken cancellationToken = default)
    {
        var uri = asset.FileUri ?? asset.ThumbnailUri;
        if (string.IsNullOrWhiteSpace(uri))
        {
            return;
        }

        if (_phoneCache.TryGetCachedPath(asset, uri, out _)) return;

        if (GoogleDriveLibraryService.IsDriveFileUri(uri))
        {
            await _drive.GetCachedFilePathAsync(uri, PhoneFileCacheService.RevisionFor(asset, uri), cancellationToken);
        }
    }

    public async Task OpenExternalAsync(EagleAsset asset)
    {
        var uri = asset.FileUri ?? asset.ThumbnailUri;
        if (string.IsNullOrWhiteSpace(uri))
        {
            throw new InvalidOperationException("開けるファイルがありません。");
        }

        if (GoogleDriveLibraryService.IsDriveFileUri(uri))
        {
            throw new InvalidOperationException("Drive API由来ファイルの外部アプリ連携はまだ未対応です。音声はアプリ内プレイヤーで再生できます。");
        }

        _documents.OpenExternal(uri, ResolveMimeType(asset));
        await Task.CompletedTask;
    }

    public async Task OpenVideoAsync(EagleAsset asset, CancellationToken cancellationToken = default)
    {
        var uri = asset.FileUri ?? asset.ThumbnailUri;
        if (string.IsNullOrWhiteSpace(uri))
        {
            throw new InvalidOperationException("再生できる動画ファイルがありません。");
        }

        var playbackPath = await GetPlaybackPathAsync(asset, cancellationToken);
        var isLocalPath = GoogleDriveLibraryService.IsDriveFileUri(uri)
            || _phoneCache.TryGetCachedPath(asset, uri, out _)
            || (Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && parsed.IsFile);
        VideoPlayerActivity.Start(playbackPath, asset.Name, isLocalPath);
    }

    public ImageSource? CreateFullSource(EagleAsset asset)
    {
        return CreateContentSource(asset, asset.FileUri ?? asset.ThumbnailUri);
    }

    public bool IsFilePathForAsset(EagleAsset asset) => IsFilePathForAsset(asset, asset.FileUri ?? asset.ThumbnailUri);

    public bool IsFilePathForAsset(EagleAsset asset, string? uri) =>
        !string.IsNullOrWhiteSpace(uri)
        && (GoogleDriveLibraryService.IsDriveFileUri(uri)
            || _phoneCache.TryGetCachedPath(asset, uri, out _)
            || (Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && parsed.IsFile));

    private static string ResolveMimeType(EagleAsset asset)
    {
        return asset.MediaKind switch
        {
            EagleAssetMediaKind.Audio => "audio/*",
            EagleAssetMediaKind.Video => "video/*",
            EagleAssetMediaKind.Image => "image/*",
            _ => "*/*"
        };
    }

    private ImageSource? CreateContentSource(EagleAsset asset, string? uri, bool thumbnail = false)
    {
        if (string.IsNullOrWhiteSpace(uri))
        {
            return null;
        }

        return ImageSource.FromStream(() =>
        {
            try
            {
                if (_phoneCache.TryGetCachedPath(asset, uri, out var cachedPath)) return File.OpenRead(cachedPath);
                if (GoogleDriveLibraryService.IsDriveFileUri(uri))
                    return _drive.OpenRead(uri, PhoneFileCacheService.RevisionFor(asset, uri));

                var stream = _documents.OpenRead(uri);
                if (!thumbnail) return stream;
                // A document provider may itself be cloud-backed. Observe only
                // the normal shelf read, never reopen it for the picker.
                var key = PhoneFileCacheKey.RevisionFor(asset, uri);
                return new ShelfThumbnailStream(stream, bytes => _displayed.Remember(key, bytes));
            }
            catch
            {
                return Stream.Null;
            }
        });
    }
}
