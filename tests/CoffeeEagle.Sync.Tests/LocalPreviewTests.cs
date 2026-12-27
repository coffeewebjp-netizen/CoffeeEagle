using CoffeeEagle.Reader.Models;
using CoffeeEagle.Reader.Pages;
using CoffeeEagle.Reader.Services;

internal static class LocalPreviewTests
{
    public static async Task RunAsync(Func<string, Func<Task>, Task> test, Action<bool, string> check)
    {
        await test("a shelf browsing copy is reused without HTTP, pruning, or accepting other revisions", async () =>
        {
            var id = "preview-" + Guid.NewGuid().ToString("N");
            var uri = $"gdrive://files/{id}/a%20cover%2EJPG";
            var asset = new EagleAsset { FileUri = "full", SizeBytes = 900, ThumbnailUri = uri, ThumbnailSizeBytes = 3 };
            var fixture = new BrowsingFixture();
            using var http = new HttpClient(fixture);
            var service = new GoogleDriveLibraryService(new(), http);
            check(GoogleDriveLibraryService.FindBrowsingCopy(asset, uri) is null, "cold lookup");
            var revision = PhoneFileCacheKey.RevisionFor(asset, uri);
            var path = await service.GetCachedFilePathAsync(uri, revision);
            var legacy = Path.Combine(Path.GetDirectoryName(path)!, id + ".jpg");
            try
            {
                File.WriteAllBytes(legacy, [9, 9, 9]);
                check(path.EndsWith(".jpg") && GoogleDriveLibraryService.FindBrowsingCopy(asset, uri) == path,
                    "the probe differs from the shelf writer");
                asset.ThumbnailFileModifiedStamp++;
                check(GoogleDriveLibraryService.FindBrowsingCopy(asset, uri) is null, "stale version accepted");
                asset.ThumbnailFileModifiedStamp--;
                File.WriteAllBytes(path, [2]);
                check(GoogleDriveLibraryService.FindBrowsingCopy(asset, uri) is null, "truncated copy accepted");
                File.WriteAllBytes(path, []);
                check(GoogleDriveLibraryService.FindBrowsingCopy(asset, uri) is null, "zero length accepted");
                check(File.Exists(legacy) && fixture.Requests == 1, "probe contacted Drive or pruned another file");
                check(GoogleDriveLibraryService.FindBrowsingCopy(asset, "content://provider/test") is null,
                    "document URI mistaken for a drive copy");
            }
            finally { File.Delete(path); File.Delete(legacy); }
        });

        await test("current cover wins over movie and previously displayed document bytes need no second open", () =>
        {
            var asset = new EagleAsset { MediaKind = EagleAssetMediaKind.Video, ThumbnailUri = "cover", FileUri = "movie" };
            string? OnlyCover(string uri) => uri == "cover" ? "local" : throw new Exception("unnecessary movie lookup");
            check(PreviewArtwork.Resolve(asset, OnlyCover) is { Source: "local", VideoFrame: false }, "cover ignored");
            byte[] data = [8, 7];
            check(PreviewArtwork.Resolve(asset, _ => null, _ => data) is { VideoFrame: false } art && art.Content == data,
                "in-memory cover ignored");
            asset.ThumbnailUri = null;
            check(PreviewArtwork.Resolve(asset, _ => null) is null, "an unavailable movie must use a placeholder");
            check(PreviewArtwork.Resolve(asset, _ => "cached") is { VideoFrame: true }, "missing thumbnail fallback");
            return Task.CompletedTask;
        });

        await test("document thumbnail mirroring is bounded and incomplete reads never become artwork", async () =>
        {
            byte[]? captured = null;
            byte[] input = [1, 2, 3, 4, 5];
            using (var partial = new ShelfThumbnailStream(new MemoryStream(input), b => captured = b))
                partial.ReadExactly(new byte[2]);
            check(captured is null, "partial shelf read leaked");
            using (var large = new ShelfThumbnailStream(new MemoryStream(new byte[2 * 1024 * 1024 + 1]), b => captured = b))
                await large.CopyToAsync(Stream.Null);
            check(captured is null, "oversized read retained");
            using var stream = new ShelfThumbnailStream(new MemoryStream(input), b => captured = b);
            using var output = new MemoryStream();
            await stream.CopyToAsync(output);
            check(input.SequenceEqual(output.ToArray()) && captured is not null && captured.SequenceEqual(input),
                "mirror altered the shelf read or lost its bytes");
        });

        await test("movie decoding coalesces by local revision, skips cancelled work and bounds retained bytes", async () =>
        {
            var cache = new PreviewCache(4);
            using var gate = new ManualResetEventSlim();
            using var cancelled = new CancellationTokenSource();
            var count = 0;
            byte[]? Decode(string key)
            {
                Interlocked.Increment(ref count);
                if (!gate.Wait(TimeSpan.FromSeconds(4))) throw new TimeoutException();
                return [1, 2, 3];
            }
            var first = cache.FrameAsync("frame-v1", Decode, default);
            var second = cache.FrameAsync("frame-v1", Decode, default);
            var abandoned = cache.FrameAsync("scrolled", Decode, cancelled.Token);
            cancelled.Cancel();
            gate.Set();
            try { await abandoned; throw new Exception("cancel ignored"); }
            catch (OperationCanceledException) { }
            check(await first == await second && count == 1, "duplicate frame extraction");
            await cache.FrameAsync("frame-v2", Decode, default);
            check(cache.Find("frame-v1") is null && cache.Find("frame-v2") is not null && count == 2, "stale frame or unbounded cache");
        });
    }

    private sealed class BrowsingFixture : HttpMessageHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) });
        }
    }
}
