using CoffeeEagle.Reader.Models;

namespace CoffeeEagle.Reader.Pages;

public sealed partial class BookshelfPage
{

    private View CreateLayout()
    {
        var logo = ReaderUi.Panel(new Image { Source = "icon.png", Aspect = Aspect.AspectFill }, ReaderUi.Surface, 14);
        logo.WidthRequest = logo.HeightRequest = 44;
        logo.VerticalOptions = LayoutOptions.Center;
        var heading = new VerticalStackLayout
        {
            Spacing = 2, VerticalOptions = LayoutOptions.Center,
            Children = { _titleLabel, _summaryLabel }
        };
        var showInfo = new TapGestureRecognizer();
        showInfo.Tapped += async (_, _) =>
        {
            if (_activeLibrary is not { } library) return;
            await DisplayAlertAsync(library.Name,
                $"{library.SourceLabel}  ·  {library.IndexedAt.ToLocalTime():yyyy/M/d HH:mm}\n{MediaCounts(library)}\n\n{library.IndexMessage}", "閉じる");
        };
        heading.GestureRecognizers.Add(showInfo);
        SemanticProperties.SetHint(heading, "ライブラリの詳細を表示");
        var topBar = new Grid
        {
            Padding = new Thickness(16, 10, 16, 12),
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) },
            ColumnSpacing = 8
        };
        topBar.Add(logo);
        topBar.Add(heading, 1);
        topBar.Add(_busyIndicator, 2);
        topBar.Add(_refreshButton, 3);

        var filters = new Grid
        {
            Padding = new Thickness(16, 0, 12, 12),
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) },
            ColumnSpacing = 6
        };
        filters.Add(_folderButton);
        filters.Add(_tagButton, 1);
        filters.Add(_densityButton, 2);

        var search = ReaderUi.SearchField(_searchBar);
        _controls.RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)];
        _controls.Add(search);
        _controls.Add(filters, 0, 1);

        _assetsView.Margin = new Thickness(12, 0);
        _assetsView.VerticalScrollBarVisibility = ScrollBarVisibility.Never;
        var gallery = new Grid { Children = { _assetsView, _emptyActions } };
        var navigation = new Grid
        {
            BackgroundColor = ReaderUi.Surface,
            Padding = new Thickness(6, 6, 6, 8),
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) }
        };
        navigation.Add(_libraryButton);
        navigation.Add(_phoneCacheButton, 1);
        navigation.Add(_offlineAudioButton, 2);

        SizeChanged += (_, _) =>
        {
            var compact = Height < 420;
            var wide = Width >= 520 && Height < 540;
            topBar.Padding = compact ? new Thickness(12, 2) : new Thickness(16, 10, 16, 12);
            navigation.IsVisible = !compact || !_searchBar.IsFocused;
            if (wide == (_controls.ColumnDefinitions.Count == 2)) return;
            _controls.ColumnDefinitions = wide ? [new(GridLength.Star), new(284)] : [new(GridLength.Star)];
            Grid.SetColumn(filters, wide ? 1 : 0);
            Grid.SetRow(filters, wide ? 0 : 1);
        };
        _searchBar.Focused += (_, _) => navigation.IsVisible = Height >= 420;
        _searchBar.Unfocused += (_, _) => navigation.IsVisible = true;

        _startupLayer.Children.Add(_startupIcon);
        var root = new Grid
        {
            RowDefinitions =
            {
                new(GridLength.Auto), new(GridLength.Auto),
                new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)
            }
        };
        root.Add(topBar);
        root.Add(_controls, 0, 1);
        root.Add(gallery, 0, 2);
        root.Add(_syncStatusPanel, 0, 3);
        root.Add(navigation, 0, 4);
        root.Add(_startupLayer);
        Grid.SetRowSpan(_startupLayer, root.RowDefinitions.Count);
        return root;
    }

    private async Task PlayStartupAnimationAsync()
    {
        if (_playedStartupAnimation)
        {
            return;
        }

        _playedStartupAnimation = true;
        _startupLayer.IsVisible = true;
        _startupLayer.InputTransparent = false;
        _startupLayer.Opacity = 1;
        _startupIcon.Opacity = 0;
        _startupIcon.Scale = 0.9;

        await _startupIcon.FadeToAsync(1, 200, Easing.CubicOut);
        await RunStartupExitAnimationAsync();
        _startupLayer.IsVisible = false;
        _startupLayer.InputTransparent = true;
    }


    private Task RunStartupExitAnimationAsync()
    {
        var completed = new TaskCompletionSource();
        var animation = new Animation();
        animation.Add(0, 1, new Animation(
            value => _startupIcon.Scale = value,
            0.9,
            1.4,
            Easing.CubicIn));
        animation.Add(0, 1, new Animation(
            value => _startupIcon.Opacity = value,
            1,
            0,
            Easing.CubicIn));
        animation.Add(0, 1, new Animation(
            value => _startupLayer.Opacity = value,
            1,
            0,
            Easing.CubicIn));
        animation.Commit(
            this,
            "StartupExit",
            rate: 16,
            length: 280,
            finished: (_, _) => completed.TrySetResult());
        return completed.Task;
    }


    private View CreateAssetCard()
    {
        var span = _state.GridSpan;
        var side = Math.Floor((_galleryWidth - (span - 1) * GallerySpacing) / span);
        var image = new PreviewImage { Aspect = Aspect.AspectFill };
        var badgeIcon = new Image { WidthRequest = 16, HeightRequest = 16 };
        var badge = ReaderUi.Panel(badgeIcon, Color.FromArgb("#B309111F"), 12);
        badge.Padding = 4;
        badge.Margin = 6;
        badge.VerticalOptions = LayoutOptions.End;
        badge.HorizontalOptions = LayoutOptions.Start;
        var thumbnail = ReaderUi.Panel(new Grid { Children = { image, badge } }, ReaderUi.Surface, span > 3 ? 9 : 14);
        thumbnail.HeightRequest = Math.Clamp(side, 48, 300);
        var title = new Label
        {
            FontSize = span > 3 ? 11 : 13, TextColor = ReaderUi.Text, MaxLines = 1,
            LineBreakMode = LineBreakMode.TailTruncation, Margin = new Thickness(2, 2, 2, 0)
        };
        var stack = new VerticalStackLayout { Spacing = 3, Children = { thumbnail, title } };
        // All cells in a given density have the same height (MeasureFirstItem).
        Label? detail = null;
        if (span == 2)
        {
            detail = new Label
            {
                TextColor = ReaderUi.Muted, FontSize = 12, Margin = new Thickness(2, 0),
                LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1
            };
            stack.Add(detail);
        }
        stack.BindingContextChanged += (_, _) =>
        {
            if (stack.BindingContext is not EagleAsset asset)
            {
                image.ShowShelf(null, Aspect.AspectFill);
                return;
            }

            var audio = asset.MediaKind == EagleAssetMediaKind.Audio;
            var thumb = _imageSources.CreateThumbnailSource(asset);
            var video = asset.MediaKind == EagleAssetMediaKind.Video;
            image.ShowShelf(thumb ?? (audio ? "ce_wave.png" : video ? "ce_video.png" : "ce_library.png"),
                thumb is not null || audio ? Aspect.AspectFill : Aspect.Center,
                video && thumb is null ? () => _imageSources.FindLocalArtwork(asset) : null);
            badge.IsVisible = asset.MediaKind == EagleAssetMediaKind.Video || (audio && thumb is not null);
            badgeIcon.Source = audio ? "ce_audio.png" : "ce_video.png";
            title.Text = string.IsNullOrWhiteSpace(asset.Name) ? asset.FileName : asset.Name;
            var meta = CreateAssetMetaText(asset);
            var tags = string.Join("  ", asset.Tags.Take(3).Select(tag => "#" + tag));
            if (detail is not null) detail.Text = string.IsNullOrEmpty(tags) ? meta : $"{meta}  {tags}";
            SemanticProperties.SetDescription(stack, $"{title.Text}  {asset.MediaKind}  {meta}  {tags}");
        };
        return stack;
    }

    private static Button NavigationAction(string text, string icon, bool active = false)
    {
        var button = ReaderUi.Action(text, icon: icon);
        button.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Top, 4);
        button.BackgroundColor = Colors.Transparent;
        button.TextColor = active ? ReaderUi.Accent : ReaderUi.Muted;
        button.FontAttributes = active ? FontAttributes.Bold : FontAttributes.None;
        button.FontSize = 12;
        button.Padding = new Thickness(1, 6);
        button.MinimumHeightRequest = 58;
        return button;
    }

    private static Button FilterAction(string text, string icon)
    {
        var button = ReaderUi.Action(text, icon: icon);
        button.FontSize = 13;
        button.Padding = new Thickness(10, 4);
        return button;
    }

    private ScrollView CreateEmptyActions()
    {
        var content = new VerticalStackLayout
        {
            Padding = new Thickness(20, 24), Spacing = 12, MaximumWidthRequest = 380,
            VerticalOptions = LayoutOptions.Center,
            Children = { _emptyTitle, _emptyLabel, _googleDriveSelectButton, _deviceFolderSelectButton }
        };
        return new ScrollView { Content = content };
    }
}
