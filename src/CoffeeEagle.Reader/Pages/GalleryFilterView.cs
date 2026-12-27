using System.ComponentModel;
using CoffeeEagle.Reader.Models;
using CoffeeEagle.Reader.Services;

namespace CoffeeEagle.Reader.Pages;

internal sealed class GalleryFilterView : ContentView
{
    private readonly TaskCompletionSource<GallerySelection?> _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly GalleryFilter _filter;
    private readonly string _shelfSearch;
    private readonly EagleImageSourceService _images;
    private readonly Dictionary<EagleAsset, PreviewArtwork> _artwork = [];
    private readonly Button _folders = Tab("フォルダ", "ce_folder.png");
    private readonly Button _tags = Tab("タグ", "ce_tag.png");
    private readonly Button _apply = ReaderUi.Action("集計中…", primary: true);
    private readonly Button _clear = ReaderUi.Action("クリア");
    private readonly SearchBar _search = ReaderUi.Search("");
    private readonly CollectionView _list = new()
    {
        SelectionMode = SelectionMode.None, ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem,
        Margin = new Thickness(12, 0)
    };
    private readonly Label _summary = new()
    {
        FontSize = 13, TextColor = ReaderUi.Text, VerticalTextAlignment = TextAlignment.Center,
        LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 2
    };
    private readonly Label _message = new()
    {
        FontSize = 14, TextColor = ReaderUi.Muted, VerticalTextAlignment = TextAlignment.Center,
        HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(16, 0)
    };
    private readonly SampleStrip _strip = new(5, 54);
    private readonly List<Option> _options = [];
    private readonly CancellationTokenSource _lifetime = new();
    private GallerySelection _draft;
    private bool _showTags;
    private bool _loading;
    private string _folderSearch = "";
    private string _tagSearch = "";

    public Task<GallerySelection?> Completion => _completion.Task;

    public GalleryFilterView(GalleryFilter filter, GallerySelection initial, string shelfSearch,
        bool showTags, EagleImageSourceService images)
    {
        _filter = filter;
        _shelfSearch = shelfSearch;
        _draft = initial;
        _images = images;
        _showTags = showTags;
        _apply.IsEnabled = _clear.IsEnabled = false;
        _list.ItemTemplate = new DataTemplate(CreateOptionView);
        _folders.Clicked += async (_, _) => await SwitchTabAsync(false);
        _tags.Clicked += async (_, _) => await SwitchTabAsync(true);
        _search.TextChanged += (_, _) => FilterOptions();
        _clear.Clicked += async (_, _) =>
        {
            if (_loading) return;
            _draft = GallerySelection.Empty;
            _folderSearch = _tagSearch = _search.Text = "";
            await RefreshAsync();
        };
        _apply.Clicked += (_, _) => { if (!_loading) Finish(_draft); };

        Content = LayoutSheet();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object? sender, EventArgs e)
    {
        Loaded -= OnLoaded;
        await RefreshAsync();
    }

    public void Cancel() => Finish(null);

    private void Finish(GallerySelection? value)
    {
        if (!_completion.TrySetResult(value)) return;
        _lifetime.Cancel();
        _lifetime.Dispose();
        _search.Unfocus();
    }

    private static Button Tab(string text, string icon)
    {
        var button = ReaderUi.Action(text, icon: icon);
        button.FontSize = 13;
        button.Padding = new Thickness(5, 2);
        button.CornerRadius = 15;
        return button;
    }

    private View LayoutSheet()
    {
        var close = ReaderUi.IconButton("ce_close.png", "絞り込みをキャンセル");
        close.Clicked += (_, _) => Cancel();
        var tabs = new Grid
        {
            Padding = new Thickness(14, 6, 4, 6), ColumnSpacing = 4,
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Auto) }
        };
        tabs.Add(_folders);
        tabs.Add(_tags, 1);
        tabs.Add(close, 2);

        var field = ReaderUi.SearchField(_search);
        var options = new Grid { Children = { _list, _message } };
        _clear.BackgroundColor = Colors.Transparent;
        _clear.TextColor = ReaderUi.Accent;
        _clear.Padding = new Thickness(8, 2);
        _clear.FontSize = 13;
        var footer = new Grid
        {
            Padding = new Thickness(16, 0, 16, 12), ColumnSpacing = 6,
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) },
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto) }
        };
        footer.Add(_summary);
        footer.Add(_clear, 1);
        _strip.Margin = new Thickness(0, 0, 0, 12);
        footer.Add(_strip, 0, 1);
        Grid.SetColumnSpan(_strip, 3);
        footer.Add(_apply, 0, 2);
        Grid.SetColumnSpan(_apply, 3);

        var layout = new Grid
        {
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }
        };
        layout.Add(tabs);
        layout.Add(field, 0, 1);
        layout.Add(options, 0, 2);
        layout.Add(footer, 0, 3);
        SizeChanged += (_, _) =>
        {
            // Preserve room to choose a row in landscape and with the keyboard up.
            var compact = Height < 390;
            var inline = compact && Width >= 430;
            _summary.IsVisible = !compact;
            _strip.IsVisible = !compact || inline;
            _strip.HeightRequest = compact ? 38 : Height < 465 ? 40 : 54;
            _strip.Margin = new Thickness(0, 0, 0, compact ? 0 : 12);
            Grid.SetRow(_strip, inline ? 0 : 1);
            Grid.SetColumnSpan(_strip, inline ? 1 : 3);
            Grid.SetColumn(_clear, compact && !inline ? 0 : 1);
            Grid.SetRow(_apply, compact ? 0 : 2);
            Grid.SetColumn(_apply, inline ? 2 : compact ? 1 : 0);
            Grid.SetColumnSpan(_apply, compact ? 1 : 3);
            footer.ColumnDefinitions[1].Width = compact && !inline ? GridLength.Star : GridLength.Auto;
        };
        return layout;
    }

    private async Task SwitchTabAsync(bool tags)
    {
        if (_loading || Completion.IsCompleted || _showTags == tags) return;
        if (_showTags) _tagSearch = _search.Text ?? "";
        else _folderSearch = _search.Text ?? "";
        _showTags = tags;
        _list.ItemsSource = null;
        _options.Clear();
        _search.Text = tags ? _tagSearch : _folderSearch;
        await RefreshAsync();
    }

    private async Task ChooseAsync(FilterRow row)
    {
        // Folder changes must stay available even with a search that matches nothing.
        if (_loading || Completion.IsCompleted || (_showTags && !row.Selected && row.Group.Count == 0)) return;
        _draft = _showTags ? _draft.ToggleTag(row.Choice.Key) : _draft with { Folder = row.Choice.Key };
        await RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (_loading || Completion.IsCompleted) return;
        _loading = true;
        _folders.IsEnabled = _tags.IsEnabled = false;
        _apply.IsEnabled = _clear.IsEnabled = false;
        _folders.Text = _draft.Folder == GalleryFilter.All ? "フォルダ" : "フォルダ 1";
        _tags.Text = _draft.Tags.Count == 0 ? "タグ" : $"タグ {_draft.Tags.Count}";
        ReaderUi.SetSelected(_folders, !_showTags);
        ReaderUi.SetSelected(_tags, _showTags);
        _search.Placeholder = _showTags ? "タグを検索" : "フォルダを検索";
        _message.IsVisible = _options.Count == 0;
        _message.Text = "集計中…";
        var token = _lifetime.Token;
        try
        {
            var preview = await Task.Run(() => _filter.Preview(_draft, _shelfSearch, _showTags, LocalArtwork, token), token);
            if (token.IsCancellationRequested) return;
            // Keep the same items and scroll position when counts change.
            if (_options.Count == preview.Rows.Count &&
                _options.Select(o => o.Row.Choice).SequenceEqual(preview.Rows.Select(r => r.Choice)))
            {
                for (var i = 0; i < _options.Count; i++) _options[i].Update(preview.Rows[i]);
                if (_options.Count == 0 || _list.ItemsSource is not List<Option> { Count: > 0 }) FilterOptions();
            }
            else
            {
                _options.Clear();
                _options.AddRange(preview.Rows.Select(row => new Option(row)));
                FilterOptions();
            }

            var conditions = new List<string>();
            if (!string.IsNullOrWhiteSpace(_shelfSearch)) conditions.Add($"「{_shelfSearch}」");
            if (_draft.Folder != GalleryFilter.All) conditions.Add(preview.FolderName);
            conditions.AddRange(_draft.Tags.Select(tag => "#" + tag));
            _summary.Text = conditions.Count == 0 ? "すべての作品" : string.Join("  ×  ", conditions);
            _strip.Show(preview.Result);
            _apply.Text = $"{preview.Result.Count:N0}件を表示";
            _apply.IsEnabled = true;
            _clear.IsEnabled = _draft.Tags.Count > 0 || _draft.Folder != GalleryFilter.All;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            if (token.IsCancellationRequested) return;
            _list.ItemsSource = null;
            _options.Clear();
            _message.Text = "プレビューを表示できません。閉じてもう一度お試しください。";
            _message.IsVisible = true;
            _apply.Text = "集計できません";
        }
        finally
        {
            _folders.IsEnabled = _tags.IsEnabled = true;
            _loading = false;
        }
    }

    // Cache local hits for this sheet. A shelf read can still complete while
    // it is open, so misses are checked again on the next choice.
    private PreviewArtwork? LocalArtwork(EagleAsset asset)
    {
        if (_artwork.TryGetValue(asset, out var hit)) return hit;
        var artwork = _images.FindLocalArtwork(asset);
        if (artwork is not null) _artwork[asset] = artwork;
        return artwork;
    }

    private void FilterOptions()
    {
        var term = _search.Text?.Trim() ?? "";
        var visible = _options.Where(o => o.Row.Choice.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase)
            || o.Row.Choice.Parent.Contains(term, StringComparison.CurrentCultureIgnoreCase)).ToList();
        _list.ItemsSource = visible;
        _message.IsVisible = visible.Count == 0;
        _message.Text = term.Length > 0 ? "一致する候補がありません" : "タグがありません";
    }

    private View CreateOptionView()
    {
        var mark = new Label
        {
            FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = ReaderUi.Ink,
            HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center
        };
        var indicator = ReaderUi.Panel(mark, ReaderUi.Raised, 6);
        indicator.WidthRequest = indicator.HeightRequest = 21;
        indicator.VerticalOptions = LayoutOptions.Center;
        indicator.Stroke = ReaderUi.Muted;
        var name = new Label
        {
            FontSize = 14, FontAttributes = FontAttributes.Bold,
            MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation
        };
        var parent = new Label
        {
            TextColor = ReaderUi.Muted, FontSize = 11, LineBreakMode = LineBreakMode.HeadTruncation, MaxLines = 1
        };
        var text = new VerticalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center, Children = { parent, name } };
        var count = new Label { FontSize = 12, TextColor = ReaderUi.Muted, VerticalTextAlignment = TextAlignment.Center };
        // Only the left part selects a candidate. A horizontal drag, including
        // a short drag near the edge of the strip, must never toggle a tag.
        var choose = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 8, Padding = new Thickness(9, 0, 8, 0), BackgroundColor = Colors.Transparent
        };
        indicator.InputTransparent = text.InputTransparent = count.InputTransparent = true;
        choose.Add(indicator);
        choose.Add(text, 1);
        choose.Add(count, 2);
        var strip = new PreviewRail(_images);
        var grid = new Grid
        {
            ColumnDefinitions = { new(new GridLength(1.5, GridUnitType.Star)), new(GridLength.Star) },
            Padding = new Thickness(0, 0, 9, 0), MinimumHeightRequest = 58
        };
        grid.Add(choose);
        grid.Add(strip, 1);
        var panel = ReaderUi.Panel(grid, ReaderUi.Surface, 15);
        panel.Margin = new Thickness(0, 2);
        panel.MinimumHeightRequest = 58;
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            if (panel.BindingContext is FilterRow row) await ChooseAsync(row);
        };
        choose.GestureRecognizers.Add(tap);
        panel.BindingContextChanged += (_, _) =>
        {
            if (panel.BindingContext is not FilterRow row)
            {
                strip.Show(null);
                return;
            }
            name.Text = (_showTags ? "# " : "") + row.Choice.Name;
            name.TextColor = row.Selected ? ReaderUi.Accent : ReaderUi.Text;
            parent.Text = row.Choice.Parent;
            parent.IsVisible = parent.Text.Length > 0;
            count.Text = $"{row.Group.Count:N0}件";
            panel.BackgroundColor = row.Selected ? ReaderUi.Selected : ReaderUi.Surface;
            panel.Opacity = _showTags && row.Group.Count == 0 && !row.Selected ? 0.52 : 1;
            indicator.BackgroundColor = row.Selected ? ReaderUi.Accent : ReaderUi.Surface;
            indicator.StrokeThickness = row.Selected ? 0 : 1.5;
            mark.Text = row.Selected ? "✓" : "";
            strip.Show(row.Group);
            SemanticProperties.SetDescription(choose,
                $"{row.Choice.Parent} {name.Text}、{count.Text}、{(row.Selected ? "選択中" : "未選択")}");
        };
        panel.SetBinding(BindingContextProperty, static (Option option) => option.Row);
        return new ContentView { Content = panel };
    }

    internal sealed class Option(FilterRow row) : INotifyPropertyChanged
    {
        public FilterRow Row { get; private set; } = row;
        public event PropertyChangedEventHandler? PropertyChanged;
        public void Update(FilterRow next)
        {
            Row = next;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Row)));
        }
    }

    private sealed class SampleStrip : Grid
    {
        private readonly PreviewImage[] _images;

        public SampleStrip(int length, int size)
        {
            ColumnSpacing = 4;
            HeightRequest = size;
            VerticalOptions = LayoutOptions.Center;
            _images = new PreviewImage[length];
            for (var i = 0; i < length; i++)
            {
                ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                var image = _images[i] = new PreviewImage();
                var tile = ReaderUi.Panel(image, ReaderUi.Raised, size > 40 ? 12 : 9);
                tile.MaximumWidthRequest = size + 6;
                tile.IsVisible = false;
                this.Add(tile, i);
            }
        }

        public void Show(PreviewGroup group)
        {
            for (var i = 0; i < _images.Length; i++)
            {
                var picture = i < group.Samples.Count ? group.Samples[i] : null;
                _images[i].Show(picture);
                ((Border)Children[i]).IsVisible = picture is not null;
            }
        }
    }
}
