using CoffeeEagle.Reader.Models;
using CoffeeEagle.Reader.Services;

namespace CoffeeEagle.Reader.Pages;

internal enum PhoneCacheStatus { Missing, ThumbnailOnly, Saved, Unknown }

internal sealed record PhoneCachePreferenceItem(string Key, string Title, string Detail, PhoneCacheStatus Status)
{
    // Only probe ordinary local copies of the indexed revision. The inclusion
    // checkbox is a separate preference and cannot establish availability.
    public static List<PhoneCachePreferenceItem> Snapshot(
        IEnumerable<EagleAsset> assets, Func<EagleAsset, string, bool> hasCopy)
    {
        return assets.DistinctBy(PhoneFileCacheKey.ExclusionKey, StringComparer.OrdinalIgnoreCase)
            .Select(asset => new PhoneCachePreferenceItem(
                PhoneFileCacheKey.ExclusionKey(asset),
                string.IsNullOrWhiteSpace(asset.Name) ? asset.FileName : asset.Name,
                asset.FileName, ReadStatus(asset)))
            .OrderBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        PhoneCacheStatus ReadStatus(EagleAsset asset)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(asset.FileUri) && hasCopy(asset, asset.FileUri))
                {
                    // Both indexers can use the thumbnail as the primary image.
                    // Conversely an original without a thumbnail has the same two URIs
                    // but no separate thumbnail metadata.
                    var preview = asset.FileUri == asset.ThumbnailUri
                        && (asset.ThumbnailSizeBytes > 0 || asset.ThumbnailFileModifiedStamp > 0);
                    return preview ? PhoneCacheStatus.ThumbnailOnly : PhoneCacheStatus.Saved;
                }
                if (!string.IsNullOrWhiteSpace(asset.ThumbnailUri) && asset.ThumbnailUri != asset.FileUri
                    && hasCopy(asset, asset.ThumbnailUri))
                    return PhoneCacheStatus.ThumbnailOnly;
                return PhoneCacheStatus.Missing;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or UriFormatException)
            {
                return PhoneCacheStatus.Unknown;
            }
        }
    }
}
