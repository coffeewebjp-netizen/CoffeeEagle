using CoffeeEagle.Reader.Models;
using CoffeeEagle.Reader.Services;

namespace CoffeeEagle.Reader.Pages;

// Only the outer CollectionView scrolls vertically. Android recycles the
// thumbnails independently within each fixed-height horizontal viewport.
internal sealed class PreviewRail : Grid
{
    private const int Visible = 3;
    private const int Gap = 4;
    private const int TileHeight = 40;
    private readonly EagleImageSourceService _images;
    private readonly CollectionView _rail = new()
    {
        ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal)
        {
            ItemSpacing = Gap,
            SnapPointsAlignment = SnapPointsAlignment.Start,
            SnapPointsType = SnapPointsType.Mandatory
        },
        SelectionMode = SelectionMode.None,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
        VerticalScrollBarVisibility = ScrollBarVisibility.Never,
        ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem,
        HeightRequest = TileHeight
    };
    private readonly Border _more;
    private PreviewGroup? _group;
    private int _tileWidth;

    public PreviewRail(EagleImageSourceService images)
    {
        _images = images;
        HeightRequest = TileHeight;
        VerticalOptions = LayoutOptions.Center;
        IsClippedToBounds = true;
        _more = ReaderUi.Panel(new Image { Source = "ce_right.png", Aspect = Aspect.AspectFit },
            Color.FromArgb("#B309111F"), 9);
        _more.WidthRequest = _more.HeightRequest = 18;
        _more.Padding = 1;
        _more.Margin = new Thickness(0, 0, 2, 0);
        _more.HorizontalOptions = LayoutOptions.End;
        _more.VerticalOptions = LayoutOptions.Center;
        _more.InputTransparent = true;
        _more.IsVisible = false;
        Children.Add(_rail);
        Children.Add(_more);
        _rail.Scrolled += (_, e) =>
            _more.IsVisible = _group is { Count: > Visible } group && e.LastVisibleItemIndex < group.Count - 1;
        SizeChanged += (_, _) =>
        {
            var width = (int)Math.Floor((Width - (Visible - 1) * Gap) / Visible);
            if (width < 1 || _tileWidth == width) return;
            _tileWidth = width;
            _rail.ItemsSource = null;
            _rail.ItemTemplate = new DataTemplate(CreateTile);
            Bind();
        };
    }

    public void Show(PreviewGroup? group)
    {
        if (ReferenceEquals(_group, group)) return;
        _group = group;
        Bind();
    }

    private void Bind()
    {
        _more.IsVisible = _group is { Count: > Visible };
        _rail.ItemsSource = null;
        if (_tileWidth < 1 || _group is not { Count: > 0 } group) return;
        SemanticProperties.SetDescription(_rail, group.Count > Visible
            ? $"プレビュー {group.Count}件。横にスワイプして続きを表示" : $"プレビュー {group.Count}件");
        _rail.ItemsSource = group.Members;
        // The outer list may reuse this control for a different tag or folder.
        if (_rail.IsLoaded) _rail.ScrollTo(0, position: ScrollToPosition.Start, animate: false);
    }

    private View CreateTile()
    {
        var image = new PreviewImage();
        var tile = ReaderUi.Panel(image, ReaderUi.Raised, 9);
        tile.WidthRequest = _tileWidth;
        tile.HeightRequest = TileHeight;
        tile.BindingContextChanged += (_, _) =>
        {
            if (tile.BindingContext is not EagleAsset asset || _group is null)
                image.Show(null);
            else if (_group.InitialArtwork(asset) is { } ready)
                image.Show(ready);
            else
                image.ShowDeferred(PreviewArtwork.Placeholder(asset), () => _images.FindLocalArtwork(asset));
        };
        return tile;
    }
}
