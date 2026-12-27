using CoffeeEagle.Reader.Models;
using CoffeeEagle.Reader.Pages;

internal static class GalleryFilterTests
{
    public static async Task RunAsync(Func<string, Func<Task>, Task> test, Action<bool, string> check)
    {
        var library = new EagleLibrary
        {
            Folders =
            [
                new() { Id = "p", Name = "親", SortOrder = 1 },
                new() { Id = "sub", Name = "子", ParentId = "P" },
                new() { Id = "c", Name = "孫", ParentId = "sub" },
                new() { Id = "other", Name = "別", SortOrder = 2 }
            ],
            Assets =
            [
                new() { Id = "a", Name = "Sunset", FolderIds = ["p", "C", "c"], Tags = ["Lake", "lake", "R"] },
                new() { Id = "b", Annotation = "sun", FolderIds = ["other"], Tags = ["lake", "B"] },
                new() { Id = "c", Name = "SUN", Tags = ["Lake", "r"] },
                new() { Id = "d", Name = "Moon", FolderIds = ["c"], Tags = ["Lake", "R"] },
                new() { Id = "e", FileName = "sun.jpg", FolderIds = ["c"], Tags = ["Lakefront", "blue"] }
            ]
        };
        var index = new GalleryFilter(library);
        const string search = "sun #la";
        var chosen = new GallerySelection("p", ["R"]);
        static PreviewArtwork Local(EagleAsset item) => new(item.Id);
        static PreviewGroup Group(FilterPreview preview, string key) =>
            preview.Rows.Single(r => r.Choice.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Group;

        await test("folder preview replaces the folder while respecting search, tags, ancestry and multi-membership", () =>
        {
            var preview = index.Preview(chosen, search, false, Local);
            check(preview.Result.Samples.Select(p => p.Source).SequenceEqual(["a"]), "wrong final preview");
            check(Group(preview, GalleryFilter.All).Count == 2 && Group(preview, GalleryFilter.Unfiled).Count == 1,
                "all/unfiled leaked a nonmatching item");
            check(Group(preview, "P").Count == 1 && Group(preview, "sub").Count == 1 &&
                Group(preview, "c").Count == 1 && Group(preview, "other").Count == 0, "folder dedup or descendants");
            check(preview.Rows.Single(r => r.Choice.Key == "c").Choice.Parent == "親 / 子", "missing hierarchy path");
            check(preview.Rows.Single(r => r.Selected).Choice.Key == "p", "selected folder");
            return Task.CompletedTask;
        });

        await test("tag counts use AND, ignore case and distinguish exact tags from partial # search", () =>
        {
            var parent = new GallerySelection("P", []);
            var preview = index.Preview(parent, search, true, Local);
            check(preview.Result.Count == 2 && Group(preview, "lake").Count == 1 && Group(preview, "B").Count == 0,
                "tag candidate membership");
            var tags = parent.ToggleTag("lake").ToggleTag("R");
            var narrowed = index.Preview(tags, search, true, Local);
            check(narrowed.Rows.Count(r => r.Selected) == 2 && Group(narrowed, "Blue").Count == 0, "AND count");
            check(narrowed.Result.Samples.Select(p => p.Source).SequenceEqual(["a"]), "exact tag also matched Lakefront");
            check(tags.ToggleTag("LAKE").Tags.SequenceEqual(["R"]), "tag toggle duplicated value");
            return Task.CompletedTask;
        });

        await test("live samples, counts and applied gallery agree for all fixture choices", () =>
        {
            foreach (var query in new[] { "", search, "SUN", " #LA   #R ", "missing" })
            foreach (var folder in new[] { GalleryFilter.All, GalleryFilter.Unfiled, "P", "c", "other" })
            foreach (var tags in new string[][] { [], ["Lake"], ["R", "Lake"], ["missing"] })
            foreach (var tagMode in new[] { true, false })
            {
                var selection = new GallerySelection(folder, tags);
                var preview = index.Preview(selection, query, tagMode, Local);
                var expected = index.Results(selection, query).Select(Local).ToArray();
                check(preview.Result.Count == expected.Length && preview.Result.Samples.SequenceEqual(expected.Take(5)),
                    "result differs from applied gallery");
                foreach (var row in preview.Rows)
                {
                    var next = tagMode
                        ? row.Selected ? selection : selection.ToggleTag(row.Choice.Key)
                        : selection with { Folder = row.Choice.Key };
                    var matches = index.Results(next, query).Select(Local).ToArray();
                    check(row.Group.Members.Select(Local).SequenceEqual(matches),
                        "scrolled items differ from applied gallery");
                    check(row.Group.Count == matches.Length && row.Group.Samples.SequenceEqual(matches.Take(3)),
                        $"prospective count or samples differ for {row.Choice.Key}");
                }
            }
            return Task.CompletedTask;
        });

        await test("each horizontal preview exposes every member once and keeps the first three local covers", () =>
        {
            foreach (var count in new[] { 0, 1, 2, 3, 4, 7, 2500 })
            {
                var items = Enumerable.Range(0, count).Select(i => new EagleAsset
                {
                    Id = i.ToString(), Name = "same", Tags = ["all", "ALL"],
                    FolderIds = ["parent", "child"], MediaKind = EagleAssetMediaKind.Video
                }).ToList();
                var collection = new GalleryFilter(new EagleLibrary
                {
                    Assets = items,
                    Folders = [new() { Id = "parent" }, new() { Id = "child", ParentId = "parent" }]
                });
                foreach (var tags in new[] { true, false })
                {
                    var lookups = 0;
                    var view = collection.Preview(new GallerySelection(GalleryFilter.All, ["all"]), "", tags,
                        item =>
                        {
                            lookups++;
                            var n = int.Parse(item.Id);
                            return n % 2 == 0 ? null : new PreviewArtwork("local-" + n, VideoFrame: true);
                        });
                    var row = Group(view, tags ? "all" : "parent");
                    var covers = items.Where((_, i) => i % 2 != 0).Take(3).ToList();
                    var expected = covers.Concat(items.Except(covers));
                    check(row.Count == count && row.Members.SequenceEqual(expected), "duplicate, missing or misordered member");
                    check(row.Samples.Count == Math.Min(3, count), "wrong initial viewport size");
                    for (var i = 0; i < row.Members.Count; i++)
                    {
                        var picture = row.InitialArtwork(row.Members[i]);
                        check(i < 3 ? picture == row.Samples[i] : picture is null, "offscreen item preloaded or wrong tile");
                        if (i < covers.Count)
                            check(picture is { VideoFrame: true } && picture.Source == "local-" + covers[i].Id, "wrong cover");
                    }
                    check(view.Result.Members.Count == 0 && view.Result.Samples.Count == Math.Min(5, count),
                        "fixed summary changed");
                    check(lookups <= 28, "scrolling support probed the entire library");
                }
            }
            return Task.CompletedTask;
        });

        await test("changing the draft discards old preview members and preserves other rows", () =>
        {
            var before = index.Preview(GallerySelection.Empty, "", true, Local);
            var after = index.Preview(chosen, search, true, Local);
            check(Group(before, "Lake").Members.Select(a => a.Id).SequenceEqual(["a", "b", "c", "d"]),
                "first browse result lost its fourth image");
            check(Group(after, "Lake").Members.Single().Id == "a" && Group(after, "B").Members.Count == 0,
                "a previous fourth image survived narrowing");
            check(Group(before, "Lake").Members.Count == 4, "other row source was mutated");
            return Task.CompletedTask;
        });

        await test("draft is isolated, stale tags are removable and clear removes the legacy selection", () =>
        {
            var state = new EagleReaderState { SelectedFolderId = "p", SelectedTag = "gone", SelectedTags = ["gone"], SearchText = search };
            var draft = GallerySelection.From(state);
            var preview = index.Preview(draft, search, true, Local);
            check(preview.Result.Count == 0 && preview.Rows.Single(row => row.Selected).Choice.Key == "gone",
                "stale filter cannot be removed");
            var updated = draft.ToggleTag("gone").ToggleTag("B") with { Folder = "other" };
            check(state.SelectedFolderId == "p" && state.SelectedTag == "gone" && state.SelectedTags.SequenceEqual(["gone"]),
                "draft leaked before commit");
            updated.ApplyTo(state);
            check(state.SelectedTag == "B" && state.SelectedFolderId == "other", "commit lost filters");
            GallerySelection.Empty.ApplyTo(state);
            check(state.SelectedTags.Count == 0 && state.SelectedTag is null && state.SearchText == search,
                "clear revived old tag or changed the shelf search");
            return Task.CompletedTask;
        });

        await test("local preview sampling prefers available artwork, caps work and never uses video or audio as an image", () =>
        {
            var data = new EagleLibrary
            {
                Assets = Enumerable.Range(0, 25).Select(i => new EagleAsset
                    { Id = i.ToString(), Tags = ["all"], MediaKind = EagleAssetMediaKind.Audio }).ToList()
            };
            var calls = 0;
            var preview = new GalleryFilter(data).Preview(GallerySelection.Empty, "", true,
                a => { calls++; return int.Parse(a.Id) < 4 ? null : Local(a); });
            check(Group(preview, "all").Samples.Select(p => p.Source).SequenceEqual(["4", "5", "6"]), "local art hidden by early cache misses");
            check(preview.Result.Count == 25 && preview.Result.Samples.Select(p => p.Source).SequenceEqual(["4", "5", "6", "7", "8"]),
                "result strip cap or count");
            check(calls < data.Assets.Count, "probes did not stop after filling samples");
            var paths = new List<string>();
            string? Lookup(string uri) { paths.Add(uri); return uri == "thumb" ? null : uri; }
            var asset = new EagleAsset { FileUri = "full", ThumbnailUri = "thumb" };
            check(PreviewArtwork.Resolve(asset, Lookup) is { Source: "full", VideoFrame: false } && paths.SequenceEqual(["thumb", "full"]), "image fallback");
            foreach (var kind in new[] { EagleAssetMediaKind.Video, EagleAssetMediaKind.Audio })
            {
                paths.Clear();
                asset.MediaKind = kind;
                var art = PreviewArtwork.Resolve(asset, Lookup);
                if (kind == EagleAssetMediaKind.Video)
                    check(art is { Source: "full", VideoFrame: true } && paths.SequenceEqual(["thumb", "full"]),
                        "a cached movie should be queued for decoding, never passed to an image decoder");
                else
                    check(art is null && paths.SequenceEqual(["thumb"]), "audio payload requested");
                paths.Clear();
                asset.ThumbnailUri = "full";
                check(PreviewArtwork.Resolve(asset, Lookup) is null && paths.Count == 0, "legacy media URI used as art");
                asset.ThumbnailUri = "thumb";
            }
            return Task.CompletedTask;
        });

        await LocalPreviewTests.RunAsync(test, check);

        await test("empty and cyclic folders stay navigable and cancelled previews stop", () =>
        {
            var odd = new GalleryFilter(new EagleLibrary
            {
                Folders = [new() { Id = "a", ParentId = "b" }, new() { Id = "b", ParentId = "a" },
                    new() { Id = "C", ParentId = "gone" }, new() { Id = "c" }],
                Assets = [new() { FolderIds = ["a", "b"] }]
            });
            var view = odd.Preview(GallerySelection.Empty, "", false, _ => null);
            check(view.Rows.Count == 5 && Group(view, "a").Count == 1 && Group(view, "b").Count == 1 &&
                Group(view, "c").Count == 0, "bad hierarchy");
            try
            {
                odd.Preview(GallerySelection.Empty, "", true, Local, new CancellationToken(true));
                throw new Exception("cancel ignored");
            }
            catch (OperationCanceledException) { }
            return Task.CompletedTask;
        });
    }
}
