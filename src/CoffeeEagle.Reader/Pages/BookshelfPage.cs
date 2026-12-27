using CoffeeEagle.Reader.Models;
using CoffeeEagle.Reader.Services;

namespace CoffeeEagle.Reader.Pages;

public sealed partial class BookshelfPage : ContentPage
{

    private const string AllFoldersId = "__all__";

    private const string UnfiledFoldersId = "__unfiled__";

    private const string RemoveLibraryPrefix = "__remove_library__:";


    private readonly EagleLibraryStore _store;

    private readonly EagleLibraryIndexer _indexer;

    private readonly EagleImageSourceService _imageSources;

    private readonly GoogleDriveLibraryService _drive;
    private readonly OfflineAudioService _offlineAudio;
    private readonly PhoneFileCacheService _phoneCache;
    private readonly Button _offlineAudioButton;
    private readonly Button _phoneCacheButton;
    private readonly Button _syncCancelButton;

    private readonly List<EagleLibrary> _libraries = [];

    private readonly List<EagleAsset> _visibleAssets = [];

    private readonly CollectionView _assetsView = new();

    private readonly SearchBar _searchBar = ReaderUi.Search("名前・タグを検索  #タグ");
    private readonly Label _titleLabel = new()
    {
        Text = "CoffeeEagle", FontSize = 23, FontAttributes = FontAttributes.Bold,
        TextColor = ReaderUi.Text, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation
    };
    private readonly Label _summaryLabel = new()
    {
        FontSize = 12, TextColor = ReaderUi.Muted, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation
    };
    private readonly Grid _controls = new();
    private readonly Label _emptyTitle = new()
    {
        TextColor = ReaderUi.Text, FontSize = 21, FontAttributes = FontAttributes.Bold,
        HorizontalTextAlignment = TextAlignment.Center
    };

    private readonly Label _syncPhaseLabel = new()
    {
        FontSize = 13,
        FontAttributes = FontAttributes.Bold,
        TextColor = ReaderUi.Accent
    };

    private readonly Label _syncTargetLabel = new()
    {
        FontSize = 12,
        TextColor = Colors.White,
        LineBreakMode = LineBreakMode.TailTruncation,
        MaxLines = 1
    };

    private readonly Label _syncMetaLabel = new()
    {
        FontSize = 12,
        TextColor = ReaderUi.Muted,
        LineBreakMode = LineBreakMode.TailTruncation,
        MaxLines = 1
    };

    private readonly Label _syncPercentLabel = new()
    {
        FontSize = 12,
        FontAttributes = FontAttributes.Bold,
        TextColor = ReaderUi.Accent,
        HorizontalTextAlignment = TextAlignment.End,
        VerticalTextAlignment = TextAlignment.Center,
        IsVisible = false
    };

    private readonly ProgressBar _syncProgressBar = new()
    {
        Progress = 0,
        ProgressColor = ReaderUi.Accent,
        BackgroundColor = ReaderUi.Raised,
        HeightRequest = 6,
        IsVisible = false
    };

    private readonly Label _emptyLabel = new()
    {
        TextColor = ReaderUi.Muted,
        HorizontalTextAlignment = TextAlignment.Center,
        VerticalTextAlignment = TextAlignment.Center
    };

    private readonly ActivityIndicator _busyIndicator = new()
    {
        Color = ReaderUi.Accent,
        WidthRequest = 22,
        HeightRequest = 22
    };

    private readonly Grid _startupLayer = new()
    {
        BackgroundColor = ReaderUi.Canvas,
        InputTransparent = false,
        Opacity = 1
    };

    private readonly Image _startupIcon = new()
    {
        Source = ImageSource.FromFile("icon.png"),
        Aspect = Aspect.AspectFit,
        WidthRequest = 180,
        HeightRequest = 180,
        HorizontalOptions = LayoutOptions.Center,
        VerticalOptions = LayoutOptions.Center,
        Scale = 0.9,
        Opacity = 0
    };

    private readonly Button _libraryButton;

    private readonly Button _folderButton;

    private readonly Button _tagButton;

    private readonly Button _densityButton;

    private readonly Button _refreshButton;

    private readonly ScrollView _emptyActions;

    private readonly Button _googleDriveSelectButton;

    private readonly Button _deviceFolderSelectButton;

    private readonly Border _syncStatusPanel;

    private EagleReaderState _state = new();

    private EagleLibrary? _activeLibrary;

    private bool _loaded;

    private bool _isBusy;

    private bool _playedStartupAnimation;

    private Action? _activeSheetCancel;

    private IDispatcherTimer? _syncTimer;

    private LibrarySyncProgress? _lastSyncProgress;

    private DateTimeOffset _syncStartedAt;

    private DateTimeOffset _syncLastUpdatedAt;

    private bool _acceptSyncProgress;

    private long _syncGeneration;

    private CancellationTokenSource? _phoneCacheCancellation;


    public BookshelfPage(
        EagleLibraryStore store,
        EagleLibraryIndexer indexer,
        EagleImageSourceService imageSources,
        GoogleDriveLibraryService drive,
        OfflineAudioService offlineAudio,
        PhoneFileCacheService phoneCache)
    {
        _store = store;
        _indexer = indexer;
        _imageSources = imageSources;
        _drive = drive;
        _offlineAudio = offlineAudio;
        _phoneCache = phoneCache;
        _offlineAudioButton = NavigationAction("音声・Watch", "ce_headphones.png");
        _phoneCacheButton = NavigationAction("端末キャッシュ", "ce_download.png");
        _syncCancelButton = ReaderUi.Action("中止");
        _syncCancelButton.IsVisible = false;
        _syncCancelButton.Clicked += (_, _) => _phoneCacheCancellation?.Cancel();
        _offlineAudioButton.Clicked += async (_, _) =>
        {
            if (!_isBusy) await Navigation.PushAsync(new OfflineAudioPage(_offlineAudio, _activeLibrary, _visibleAssets.ToArray(), _imageSources, _store));
        };

        Title = "CoffeeEagle";
        BackgroundColor = ReaderUi.Canvas;
        SafeAreaEdges = SafeAreaEdges.All;
        NavigationPage.SetHasNavigationBar(this, false);

        _libraryButton = NavigationAction("ライブラリ", "ce_library.png", active: true);
        _folderButton = FilterAction("フォルダ", "ce_folder.png");
        _tagButton = FilterAction("タグ", "ce_tag.png");
        _densityButton = FilterAction("3列", "ce_grid.png");
        _refreshButton = ReaderUi.Action("更新", primary: true, icon: "ce_refresh.png");
        _googleDriveSelectButton = ReaderUi.Action("Google Drive から追加", primary: true);
        _deviceFolderSelectButton = ReaderUi.Action("端末・同期フォルダから追加");
        _syncStatusPanel = CreateSyncStatusPanel();
        _emptyActions = CreateEmptyActions();
        _libraryButton.Clicked += async (_, _) => await ShowLibraryMenuAsync();
        _phoneCacheButton.Clicked += async (_, _) => await ShowPhoneCachePreferencesAsync();
        _folderButton.Clicked += async (_, _) => await ShowFolderMenuAsync();
        _tagButton.Clicked += async (_, _) => await ShowTagMenuAsync();
        _densityButton.Clicked += async (_, _) => await CycleDensityAsync();
        _refreshButton.Clicked += async (_, _) => await RefreshActiveLibraryAsync();
        _googleDriveSelectButton.Clicked += async (_, _) => await AddGoogleDriveApiLibraryAsync();
        _deviceFolderSelectButton.Clicked += async (_, _) => await AddLibraryAsync();
        _searchBar.TextChanged += (_, e) => UpdateSearch(e.NewTextValue ?? string.Empty);
        _searchBar.SearchButtonPressed += async (_, _) => await SaveStateAsync();
        _searchBar.Unfocused += async (_, _) => await SaveStateAsync();

        _assetsView.SelectionMode = SelectionMode.Single;
        _assetsView.ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem;
        _assetsView.SelectionChanged += OnAssetSelected;

        Content = CreateLayout();
        ApplyDensity(refresh: false);
        _assetsView.SizeChanged += (_, _) =>
        {
            if (_assetsView.Width <= 0 || Math.Abs(_galleryWidth - _assetsView.Width) < 1) return;
            _galleryWidth = _assetsView.Width;
            _assetsView.ItemTemplate = new DataTemplate(CreateAssetCard);
        };
    }


    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _ = PlayStartupAnimationAsync();
        if (_loaded)
        {
            RefreshVisibleAssets();
            return;
        }

        _loaded = true;
        await LoadStateAsync();
    }


    protected override bool OnBackButtonPressed()
    {
        if (_activeSheetCancel is not null)
        {
            _activeSheetCancel.Invoke();
            return true;
        }

        return base.OnBackButtonPressed();
    }


    private async Task LoadStateAsync()
    {
        SetBusy(true, "読み込み中...");
        try
        {
            _state = await _store.LoadAsync();
            _state.Libraries = EagleLibraryIdentity.Deduplicate(_state.Libraries, _state.ActiveLibraryId);
            _libraries.Clear();
            _libraries.AddRange(_state.Libraries);
            _activeLibrary = _libraries.FirstOrDefault(library =>
                    string.Equals(library.Id, _state.ActiveLibraryId, StringComparison.Ordinal))
                ?? _libraries.FirstOrDefault();
            _state.ActiveLibraryId = _activeLibrary?.Id;
            _searchBar.Text = _state.SearchText;
            ApplyDensity(refresh: true);
        }
        finally
        {
            SetBusy(false);
        }
    }



    private async Task CycleDensityAsync()
    {
        _state.GridSpan = _state.GridSpan >= 5 ? 2 : _state.GridSpan + 1;
        ApplyDensity(refresh: true);
        await SaveStateAsync();
    }


    private void UpdateSearch(string text)
    {
        _state.SearchText = text;
        RefreshVisibleAssets();
    }


    private void RefreshVisibleAssets()
    {
        _visibleAssets.Clear();
        if (_activeLibrary is not null)
        {
            _visibleAssets.AddRange(_activeLibrary.Assets.Where(MatchesFilters));
        }

        _assetsView.ItemsSource = null;
        _assetsView.ItemsSource = _visibleAssets;
        UpdateHeaderText();
    }


    private bool MatchesSelectedFolder(EagleAsset asset, string folderId)
    {
        if (folderId == UnfiledFoldersId)
        {
            return asset.FolderIds.Count == 0;
        }

        if (_activeLibrary is null)
        {
            return true;
        }

        return asset.FolderIds.Any(assetFolderId => IsFolderOrDescendant(_activeLibrary, assetFolderId, folderId));
    }


    private static bool IsFolderOrDescendant(EagleLibrary library, string folderId, string ancestorFolderId)
    {
        if (string.Equals(folderId, ancestorFolderId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var foldersById = library.Folders.ToDictionary(folder => folder.Id, StringComparer.OrdinalIgnoreCase);
        var currentId = folderId;
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (foldersById.TryGetValue(currentId, out var folder)
            && !string.IsNullOrWhiteSpace(folder.ParentId)
            && visited.Add(currentId))
        {
            if (string.Equals(folder.ParentId, ancestorFolderId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            currentId = folder.ParentId;
        }

        return false;
    }

    private bool MatchesFilters(EagleAsset asset)
    {
        var folderId = _state.SelectedFolderId;
        if (!string.IsNullOrWhiteSpace(folderId)
            && folderId != AllFoldersId
            && !MatchesSelectedFolder(asset, folderId))
        {
            return false;
        }

        if (_state.SelectedTags.Count > 0
            && !_state.SelectedTags.All(selectedTag => asset.Tags.Any(tag => string.Equals(tag, selectedTag, StringComparison.CurrentCultureIgnoreCase))))
        {
            return false;
        }

        var terms = (_state.SearchText ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var term in terms)
        {
            if (term.StartsWith('#'))
            {
                var tagTerm = term[1..];
                if (!asset.Tags.Any(tag => tag.Contains(tagTerm, StringComparison.CurrentCultureIgnoreCase)))
                {
                    return false;
                }
            }
            else if (!asset.SearchBlob.Contains(term, StringComparison.CurrentCultureIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }


    private async void OnAssetSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not EagleAsset asset)
        {
            return;
        }

        _assetsView.SelectedItem = null;
        var index = _visibleAssets.IndexOf(asset);
        if (index < 0)
        {
            return;
        }

        if (asset.MediaKind == EagleAssetMediaKind.Image)
        {
            var imageAssets = _visibleAssets.Where(item => item.MediaKind == EagleAssetMediaKind.Image).ToList();
            var imageIndex = imageAssets.FindIndex(item => string.Equals(item.Id, asset.Id, StringComparison.Ordinal));
            await Navigation.PushAsync(new ViewerPage(imageAssets, Math.Max(0, imageIndex), _imageSources, _store));
            return;
        }

        if (asset.MediaKind == EagleAssetMediaKind.Audio)
        {
            await Navigation.PushAsync(new AudioPlayerPage(_visibleAssets.ToList(), index, _imageSources, _store));
            return;
        }

        if (asset.MediaKind == EagleAssetMediaKind.Video)
        {
            // Do not clear a concurrent library update’s busy state when playback starts.
            var ownsBusyState = !_isBusy;
            if (ownsBusyState) SetBusy(true, "動画を準備中...");
            try
            {
                await _imageSources.OpenVideoAsync(asset);
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("再生できません", ex.Message, "OK");
            }
            finally
            {
                if (ownsBusyState) SetBusy(false);
            }

            return;
        }

        try
        {
            await _imageSources.OpenExternalAsync(asset);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("開けません", ex.Message, "OK");
        }
    }


    private void ApplyDensity(bool refresh)
    {
        _state.GridSpan = Math.Clamp(_state.GridSpan <= 0 ? 3 : _state.GridSpan, 2, 5);
        _densityButton.Text = $"{_state.GridSpan}列";
        SemanticProperties.SetHint(_densityButton, "タップで表示列数を変更");
        _assetsView.ItemTemplate = new DataTemplate(CreateAssetCard);
        _assetsView.ItemsLayout = new GridItemsLayout(_state.GridSpan, ItemsLayoutOrientation.Vertical)
        {
            HorizontalItemSpacing = GallerySpacing,
            VerticalItemSpacing = 12
        };

        if (refresh)
        {
            RefreshVisibleAssets();
        }
    }


    private void UpdateHeaderText()
    {
        var library = _activeLibrary;
        _titleLabel.Text = library?.Name ?? "CoffeeEagle";
        _controls.IsVisible = _refreshButton.IsVisible = library is not null;
        _phoneCacheButton.IsEnabled = !_isBusy && library is not null;
        _folderButton.Text = ResolveSelectedFolderName();
        _tagButton.Text = _state.SelectedTags.Count == 0 ? "タグ" : $"タグ {_state.SelectedTags.Count}";
        ReaderUi.SetSelected(_folderButton, !IsSelectedFolder(AllFoldersId));
        ReaderUi.SetSelected(_tagButton, _state.SelectedTags.Count > 0);
        _densityButton.BackgroundColor = Colors.Transparent;
        _emptyActions.IsVisible = _visibleAssets.Count == 0;
        var setup = library is null || library.Assets.Count == 0;
        _googleDriveSelectButton.IsVisible = _deviceFolderSelectButton.IsVisible = setup;
        _emptyTitle.Text = library is null ? "ライブラリを追加" : setup ? "まだ項目がありません" : "該当する項目がありません";
        _emptyLabel.Text = setup
            ? "EAGLE の .library フォルダを選択します。\n元のファイルは変更しません。"
            : "検索語やフォルダ、タグを変更してください。";
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        _summaryLabel.TextColor = ReaderUi.Muted;
        if (_activeLibrary is not { } library)
        {
            _summaryLabel.Text = "EAGLE ライブラリ";
            return;
        }

        var count = _visibleAssets.Count == library.Assets.Count
            ? $"{library.Assets.Count:N0}件"
            : $"{_visibleAssets.Count:N0} / {library.Assets.Count:N0}件";
        if (HasIndexWarning(library.IndexMessage))
        {
            _summaryLabel.Text = $"{count}  ·  一部を読み込めません  ›";
            _summaryLabel.TextColor = ReaderUi.Danger;
            return;
        }
        _summaryLabel.Text = $"{count}  ·  {library.SourceLabel}  ·  {library.IndexedAt.ToLocalTime():M/d HH:mm}";
    }

    private static string MediaCounts(EagleLibrary library)
    {
        var images = library.Assets.Count(asset => asset.MediaKind == EagleAssetMediaKind.Image);
        var audio = library.Assets.Count(asset => asset.MediaKind == EagleAssetMediaKind.Audio);
        var video = library.Assets.Count(asset => asset.MediaKind == EagleAssetMediaKind.Video);
        return $"画像 {images:N0}   音声 {audio:N0}   動画 {video:N0}";
    }

    private static bool HasIndexWarning(string? message) =>
        !string.IsNullOrWhiteSpace(message) && System.Text.RegularExpressions.Regex.IsMatch(
            message, @"mtime-read-fail|(?:read-fail|unresolved|not-found|metadata-missing) [1-9]",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private string ResolveSelectedFolderName()
    {
        if (_state.SelectedFolderId == UnfiledFoldersId)
        {
            return "未分類";
        }

        if (_activeLibrary is null || string.IsNullOrWhiteSpace(_state.SelectedFolderId) || _state.SelectedFolderId == AllFoldersId)
        {
            return "フォルダ";
        }

        return _activeLibrary.Folders.FirstOrDefault(folder =>
                string.Equals(folder.Id, _state.SelectedFolderId, StringComparison.OrdinalIgnoreCase))?.Name
            ?? "フォルダ";
    }


    private async Task SaveStateAsync()
    {
        _state.Libraries = _libraries;
        _state.ActiveLibraryId = _activeLibrary?.Id;
        await _store.SaveAsync(_state);
    }


    private void SetBusy(bool isBusy, string? message = null)
    {
        _isBusy = isBusy;
        _busyIndicator.IsRunning = isBusy;
        _busyIndicator.IsVisible = isBusy;
        _refreshButton.IsEnabled = !isBusy;
        _libraryButton.IsEnabled = !isBusy;
        _folderButton.IsEnabled = !isBusy;
        _tagButton.IsEnabled = !isBusy;
        _densityButton.IsEnabled = !isBusy;
        _phoneCacheButton.IsEnabled = !isBusy && _activeLibrary is not null;
        _offlineAudioButton.IsEnabled = !isBusy;
        _googleDriveSelectButton.IsEnabled = !isBusy;
        _deviceFolderSelectButton.IsEnabled = !isBusy;
        if (!string.IsNullOrWhiteSpace(message))
        {
            _summaryLabel.Text = message;
        }
        else if (!isBusy) UpdateSummary();
    }


    private const double GallerySpacing = 8;
    private double _galleryWidth = 328;

    private static string CreateAssetMetaText(EagleAsset asset)
    {
        var extension = string.IsNullOrWhiteSpace(asset.Extension) ? "FILE" : asset.Extension.TrimStart('.').ToUpperInvariant();
        var size = FormatBytes(asset.SizeBytes);
        return string.IsNullOrWhiteSpace(size) ? extension : $"{extension}  ·  {size}";
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0)
        {
            return string.Empty;
        }

        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var size = (double)bytes;
        var unitIndex = 0;
        while (size >= 1024 && unitIndex < units.Length - 1)
        {
            size /= 1024;
            unitIndex++;
        }

        return unitIndex == 0 ? $"{bytes} B" : $"{size:0.0} {units[unitIndex]}";
    }
}
