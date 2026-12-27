using CoffeeEagle.Reader.Models;

namespace CoffeeEagle.Reader.Pages;

// A draft never shares a mutable tag list with the saved gallery.
internal sealed record GallerySelection(string Folder, IReadOnlyList<string> Tags)
{
    public static readonly GallerySelection Empty = new(GalleryFilter.All, []);

    public static GallerySelection From(EagleReaderState state) => new(
        string.IsNullOrWhiteSpace(state.SelectedFolderId) ? GalleryFilter.All : state.SelectedFolderId,
        state.SelectedTags.Distinct(GalleryFilter.TagComparer).ToArray());

    public GallerySelection ToggleTag(string tag)
    {
        var updated = Tags.ToHashSet(GalleryFilter.TagComparer);
        if (!updated.Add(tag)) updated.Remove(tag);
        return this with { Tags = updated.Order(GalleryFilter.TagComparer).ToArray() };
    }

    public void ApplyTo(EagleReaderState state)
    {
        state.SelectedFolderId = Folder;
        state.SelectedTags = Tags.ToList();
        state.SelectedTag = Tags.FirstOrDefault();
    }
}

internal sealed record FilterChoice(string Key, string Name, string Parent = "");
internal sealed record FilterRow(FilterChoice Choice, bool Selected, PreviewGroup Group);
internal sealed record FilterPreview(IReadOnlyList<FilterRow> Rows, PreviewGroup Result, string FolderName);

// A file-backed picture, a small copy of already displayed artwork, or an
// instruction to decode a local movie only once its tile is on screen.
internal sealed record PreviewArtwork(string Source, bool VideoFrame = false, byte[]? Content = null)
{
    public static PreviewArtwork Placeholder(EagleAsset asset) => new(asset.MediaKind switch
    {
        EagleAssetMediaKind.Audio => "ce_wave.png",
        EagleAssetMediaKind.Video => "ce_video.png",
        _ => "ce_library.png"
    });

    public static PreviewArtwork? Resolve(EagleAsset asset, Func<string, string?> localPath,
        Func<string, byte[]?>? displayed = null)
    {
        PreviewArtwork? Picture(string uri)
        {
            if (localPath(uri) is { } path) return new(path);
            return displayed?.Invoke(uri) is { } bytes ? new(uri, Content: bytes) : null;
        }

        var image = asset.MediaKind == EagleAssetMediaKind.Image;
        var distinct = asset.FileUri != asset.ThumbnailUri;
        if (!string.IsNullOrWhiteSpace(asset.ThumbnailUri) && (image || distinct)
            && Picture(asset.ThumbnailUri) is { } thumbnail) return thumbnail;
        if (!distinct || string.IsNullOrWhiteSpace(asset.FileUri)) return null;
        if (image) return Picture(asset.FileUri);
        if (asset.MediaKind == EagleAssetMediaKind.Video && localPath(asset.FileUri) is { } movie)
            return new(movie, VideoFrame: true);
        return null;
    }
}

internal sealed class PreviewGroup(int limit, bool browsable = true)
{
    public int Count { get; private set; }
    public List<PreviewArtwork> Samples { get; } = [];
    public List<EagleAsset> Members { get; } = [];
    private int _localCount;

    public void Add(EagleAsset asset, Func<EagleAsset, PreviewArtwork?> localPath)
    {
        Count++;
        // Keep the same preferred covers at the front. The rest are lightweight
        // references in library order. No extra cache lookups for offscreen items.
        if (_localCount < limit && localPath(asset) is { } path)
        {
            if (Samples.Count == limit) Samples.RemoveAt(limit - 1);
            Samples.Insert(_localCount, path);
            if (browsable) Members.Insert(_localCount, asset);
            _localCount++;
        }
        else
        {
            if (browsable) Members.Add(asset);
            if (Samples.Count < limit) Samples.Add(PreviewArtwork.Placeholder(asset));
        }
    }

    public PreviewArtwork? InitialArtwork(EagleAsset asset)
    {
        for (var i = 0; i < Samples.Count && i < Members.Count; i++)
            if (ReferenceEquals(Members[i], asset)) return Samples[i];
        return null;
    }
}

// One index per loaded library. Both gallery and preview walk the same entries
// in library order. A multi-folder asset contributes to each ancestor only once.
internal sealed class GalleryFilter
{
    public const string All = "__all__";
    public const string Unfiled = "__unfiled__";
    public static readonly StringComparer TagComparer = StringComparer.CurrentCultureIgnoreCase;
    private static readonly StringComparer FolderComparer = StringComparer.OrdinalIgnoreCase;
    private readonly List<FilterChoice> _folders = [new(All, "すべて"), new(Unfiled, "未分類")];
    private readonly List<FilterChoice> _tags;
    private readonly List<Entry> _entries = [];
    public EagleLibrary Library { get; }

    private sealed record Entry(EagleAsset Asset, string[] Folders, string[] Tags);

    public GalleryFilter(EagleLibrary library)
    {
        Library = library;
        var folders = library.Folders
            .Where(f => !string.IsNullOrWhiteSpace(f.Id) && !FolderComparer.Equals(f.Id, All) && !FolderComparer.Equals(f.Id, Unfiled))
            .DistinctBy(f => f.Id, FolderComparer)
            .OrderBy(f => f.SortOrder).ThenBy(f => f.Name, TagComparer).ToList();
        var byId = folders.ToDictionary(f => f.Id, FolderComparer);
        var children = folders.ToLookup(f => f.ParentId is not null && byId.ContainsKey(f.ParentId)
            ? f.ParentId : string.Empty, FolderComparer);
        var seen = new HashSet<string>(FolderComparer);
        // Include orphans and malformed cycles without recursive traversal.
        foreach (var root in children[string.Empty].Concat(folders))
        {
            if (seen.Contains(root.Id)) continue;
            var pending = new Stack<(EagleFolder Folder, string Parent)>();
            pending.Push((root, ""));
            while (pending.TryPop(out var node))
            {
                var folder = node.Folder;
                if (!seen.Add(folder.Id)) continue;
                _folders.Add(new FilterChoice(folder.Id, folder.Name, node.Parent));
                var path = node.Parent.Length == 0 ? folder.Name : $"{node.Parent} / {folder.Name}";
                foreach (var child in children[folder.Id].Reverse()) pending.Push((child, path));
            }
        }

        var tags = new HashSet<string>(TagComparer);
        var membership = new HashSet<string>(FolderComparer);
        foreach (var asset in library.Assets)
        {
            membership.Clear();
            membership.Add(All);
            if (asset.FolderIds.Count == 0) membership.Add(Unfiled);
            foreach (var id in asset.FolderIds)
            {
                var current = id;
                while (!string.IsNullOrWhiteSpace(current) && membership.Add(current)
                    && byId.TryGetValue(current, out var folder))
                    current = folder.ParentId;
            }

            var uniqueTags = asset.Tags.Distinct(TagComparer).ToArray();
            tags.UnionWith(uniqueTags);
            _entries.Add(new Entry(asset, membership.ToArray(), uniqueTags));
        }
        _tags = tags.Order(TagComparer).Select(tag => new FilterChoice(tag, tag)).ToList();
    }

    public IEnumerable<EagleAsset> Results(GallerySelection selection, string search) =>
        MatchingTagsAndSearch(selection, search).Where(e => e.Folders.Contains(selection.Folder, FolderComparer))
            .Select(e => e.Asset);

    public FilterPreview Preview(GallerySelection selection, string search, bool showTags,
        Func<EagleAsset, PreviewArtwork?> localPath, CancellationToken token = default)
    {
        var choices = showTags ? _tags : _folders;
        var comparer = showTags ? TagComparer : FolderComparer;
        var selected = showTags ? selection.Tags.ToHashSet(comparer) : new HashSet<string>(comparer) { selection.Folder };
        var groups = choices.ToDictionary(c => c.Key, _ => new PreviewGroup(3), comparer);
        var result = new PreviewGroup(5, browsable: false);
        foreach (var entry in MatchingTagsAndSearch(selection, search, token))
        {
            // Choosing a folder replaces the folder constraint. Choosing a tag
            // intersects with the active folder AND all already selected tags.
            var inFolder = entry.Folders.Contains(selection.Folder, FolderComparer);
            if (inFolder) result.Add(entry.Asset, localPath);
            if (showTags && !inFolder) continue;
            foreach (var key in showTags ? entry.Tags : entry.Folders)
                if (groups.TryGetValue(key, out var group)) group.Add(entry.Asset, localPath);
        }
        var rows = choices.Select(c => new FilterRow(c, selected.Contains(c.Key), groups[c.Key])).ToList();
        // A tag can disappear from the source between launches. Keep it removable.
        if (showTags)
            foreach (var key in selected.Where(key => !groups.ContainsKey(key)))
                rows.Insert(0, new FilterRow(new FilterChoice(key, key), true, new PreviewGroup(3)));

        var name = _folders.FirstOrDefault(c => FolderComparer.Equals(c.Key, selection.Folder))?.Name;
        return new FilterPreview(rows, result, name ?? "不明なフォルダ");
    }

    private IEnumerable<Entry> MatchingTagsAndSearch(GallerySelection selection, string search,
        CancellationToken token = default)
    {
        var terms = search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var entry in _entries)
        {
            token.ThrowIfCancellationRequested();
            if (selection.Tags.Count > 0 && !selection.Tags.All(tag => entry.Tags.Contains(tag, TagComparer))) continue;
            string? blob = null;
            var match = true;
            foreach (var term in terms)
            {
                match = term.StartsWith('#')
                    ? entry.Tags.Any(tag => tag.Contains(term[1..], StringComparison.CurrentCultureIgnoreCase))
                    : (blob ??= entry.Asset.SearchBlob).Contains(term, StringComparison.CurrentCultureIgnoreCase);
                if (!match) break;
            }
            if (match) yield return entry;
        }
    }
}
