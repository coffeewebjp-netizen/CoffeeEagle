using Android.Graphics;
using Android.Media;

namespace CoffeeEagle.Reader.Services;

internal static class VideoCover
{
    private static readonly PreviewCache Frames = new(4 * 1024 * 1024);
    private const int Edge = 320;

    public static Task<byte[]?> ReadAsync(string path, CancellationToken token) =>
        Frames.FrameAsync(path, Decode, token);

    // Only paths verified by the local cache lookup reach this method. Never
    // give the platform a provider URI, URL, or a raw movie as an ImageSource.
    private static byte[]? Decode(string path)
    {
        if (!System.IO.Path.IsPathFullyQualified(path) || !File.Exists(path)) return null;
        using var reader = new MediaMetadataRetriever();
        try
        {
            reader.SetDataSource(path);
            // Let the platform choose a representative frame (time < 0).
            using var frame = OperatingSystem.IsAndroidVersionAtLeast(27)
                ? reader.GetScaledFrameAtTime(-1, Option.ClosestSync, Edge, Edge)
                : reader.GetFrameAtTime(-1, Option.ClosestSync);
            if (frame is null) return null;
            using var output = new MemoryStream();
            if (Math.Max(frame.Width, frame.Height) > Edge)
            {
                var scale = (double)Edge / Math.Max(frame.Width, frame.Height);
                using var small = Bitmap.CreateScaledBitmap(frame, Math.Max(1, (int)(frame.Width * scale)),
                    Math.Max(1, (int)(frame.Height * scale)), true);
                if (small?.Compress(Bitmap.CompressFormat.Jpeg!, 85, output) != true) return null;
            }
            else if (!frame.Compress(Bitmap.CompressFormat.Jpeg!, 85, output)) return null;
            return output.ToArray();
        }
        catch (Exception ex) when (ex is Java.Lang.Exception or IOException or ArgumentException
            or UnauthorizedAccessException or InvalidOperationException) { return null; }
        finally
        {
            try { reader.Release(); }
            catch (Exception ex) when (ex is Java.Lang.Exception or IOException) { }
        }
    }
}
