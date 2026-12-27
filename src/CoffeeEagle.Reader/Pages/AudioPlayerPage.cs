using MediaPlayer = Android.Media.MediaPlayer;
using AndroidUri = Android.Net.Uri;
using CoffeeEagle.Reader.Models;
using CoffeeEagle.Reader.Services;
using CoffeeEagle.Offline;

namespace CoffeeEagle.Reader.Pages;

public sealed class AudioPlayerPage : ContentPage
{
    private readonly IReadOnlyList<EagleAsset> _assets;
    private int _index;
    private readonly EagleImageSourceService _mediaSources;
    private readonly EagleLibraryStore _store;
    private MediaPlayer? _player;
    private bool _isPrepared;
    private bool _isSeeking;
    private bool _disposed;
    private bool _continuousPlayback = true;
    private LrcLyrics? _lyrics;
    private CancellationTokenSource? _lyricsLoad;
    private int _trackGeneration;
    private readonly Label _lyricPrevious = LyricLabel(14, "#ABB7CA");
    private readonly Label _lyricCurrent = LyricLabel(20, "#91D5FF");
    private readonly Label _lyricNext = LyricLabel(14, "#ABB7CA");
    private readonly Label _lyricStatus = LyricLabel(12, "#ABB7CA");
    private readonly Button _reloadLyrics = ReaderUi.Action("歌詞を更新");

    private readonly Label _titleLabel = new()
    {
        TextColor = Colors.White,
        FontSize = 22,
        FontAttributes = FontAttributes.Bold,
        HorizontalTextAlignment = TextAlignment.Center,
        LineBreakMode = LineBreakMode.TailTruncation,
        MaxLines = 2
    };

    private readonly Label _metaLabel = new()
    {
        TextColor = ReaderUi.Muted,
        FontSize = 13,
        HorizontalTextAlignment = TextAlignment.Center
    };

    private readonly Slider _positionSlider = new()
    {
        Minimum = 0,
        Maximum = 1,
        MinimumTrackColor = ReaderUi.Accent,
        MaximumTrackColor = ReaderUi.Raised,
        ThumbColor = Colors.White
    };

    private readonly Label _timeLabel = new()
    {
        TextColor = ReaderUi.Muted,
        FontSize = 13,
        HorizontalTextAlignment = TextAlignment.Center
    };

    private readonly Image _artwork = new() { Aspect = Aspect.AspectFill };
    private readonly ImageButton _playButton = ReaderUi.IconButton("ce_play.png", "再生", 72);
    private readonly ImageButton _previousButton = ReaderUi.IconButton("ce_previous.png", "前の曲", 56);
    private readonly ImageButton _nextButton = ReaderUi.IconButton("ce_next.png", "次の曲", 56);
    private readonly Button _continuousButton = ReaderUi.Action("連続 ON");
    private bool? _playing;

    public AudioPlayerPage(IReadOnlyList<EagleAsset> assets, int startIndex, EagleImageSourceService mediaSources, EagleLibraryStore store)
    {
        _mediaSources = mediaSources;
        _store = store;
        _assets = assets.Where(asset => asset.MediaKind == EagleAssetMediaKind.Audio).ToList();
        var startAsset = assets.ElementAtOrDefault(startIndex);
        _index = startAsset is null ? 0 : Math.Max(0, _assets.ToList().FindIndex(asset => asset.Id == startAsset.Id));

        Title = "Audio";
        BackgroundColor = ReaderUi.Canvas;
        SafeAreaEdges = SafeAreaEdges.All;
        NavigationPage.SetHasNavigationBar(this, false);
        Content = CreateLayout();
        WireEvents();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var state = await _store.LoadAsync();
        _continuousPlayback = state.AudioContinuousPlayback;
        UpdateContinuousButton();

        if (_player is null)
        {
            await LoadCurrentAsync(autoPlay: true);
            StartPositionTimer();
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        DisposePlayer();
    }

    private View CreateLayout()
    {
        var backButton = ReaderUi.IconButton("ce_back.png", "戻る");
        backButton.Clicked += async (_, _) => await Navigation.PopAsync();
        var top = new Grid
        {
            Padding = new Thickness(8, 4),
            ColumnDefinitions = { new(48), new(GridLength.Star), new(48) }
        };
        top.Add(backButton);
        top.Add(_metaLabel, 1);
        _metaLabel.VerticalTextAlignment = TextAlignment.Center;
        _playButton.BackgroundColor = ReaderUi.Accent;
        _playButton.Padding = 20;
        SemanticProperties.SetDescription(_positionSlider, "再生位置");
        var transportControls = new HorizontalStackLayout
        {
            Spacing = 16, HorizontalOptions = LayoutOptions.Center,
            Children = { _previousButton, _playButton, _nextButton }
        };
        var optionControls = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 10, MaximumWidthRequest = 360
        };
        optionControls.Add(_continuousButton);
        optionControls.Add(_reloadLyrics, 1);

        var cover = ReaderUi.Panel(_artwork, ReaderUi.Raised, 26);
        cover.HorizontalOptions = LayoutOptions.Center;
        cover.WidthRequest = cover.HeightRequest = 164;
        SizeChanged += (_, _) => cover.WidthRequest = cover.HeightRequest = Math.Clamp(Height * 0.24, 104, 220);

        var lyrics = ReaderUi.Panel(new VerticalStackLayout
        {
            Spacing = 10, Padding = 16,
            Children = { _lyricStatus, _lyricPrevious, _lyricCurrent, _lyricNext }
        }, ReaderUi.Surface, 22);
        var panel = new VerticalStackLayout
        {
            Padding = new Thickness(22, 8, 22, 24), Spacing = 16,
            Children =
            {
                cover, _titleLabel,
                new VerticalStackLayout { Children = { _positionSlider, _timeLabel } },
                transportControls, optionControls, lyrics
            }
        };
        var root = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
        root.Add(top);
        root.Add(new ScrollView { Content = panel }, 0, 1);
        return root;
    }

    private void SetPlayIcon(bool playing)
    {
        if (_playing == playing) return;
        _playing = playing;
        _playButton.Source = playing ? "ce_pause.png" : "ce_play.png";
        SemanticProperties.SetDescription(_playButton, playing ? "一時停止" : "再生");
    }

    private void WireEvents()
    {
        _playButton.Clicked += (_, _) => TogglePlayback();
        _previousButton.Clicked += async (_, _) => await MoveAsync(-1);
        _nextButton.Clicked += async (_, _) => await MoveAsync(1);
        _continuousButton.Clicked += async (_, _) => await ToggleContinuousPlaybackAsync();
        _reloadLyrics.Clicked += async (_, _) =>
        {
            if (_assets.Count > 0 && !_disposed) await LoadLyricsAsync(_assets[_index]);
        };
        _positionSlider.DragStarted += (_, _) => _isSeeking = true;
        _positionSlider.DragCompleted += (_, _) =>
        {
            if (_player is not null && _isPrepared)
            {
                _player.SeekTo((int)_positionSlider.Value);
            }

            _isSeeking = false;
        };
    }

    private async Task LoadCurrentAsync(bool autoPlay)
    {
        DisposePlayer();
        _disposed = false;
        _isPrepared = false;
        _positionSlider.Value = 0;
        _positionSlider.Maximum = 1;
        SetPlayIcon(false);
        _playButton.IsEnabled = false;

        if (_assets.Count == 0)
        {
            _titleLabel.Text = "再生できる音声がありません";
            _metaLabel.Text = string.Empty;
            _timeLabel.Text = "00:00 / 00:00";
            return;
        }

        var asset = _assets[_index];
        var generation = _trackGeneration;
        _ = LoadLyricsAsync(asset);
        _artwork.Source = _mediaSources.CreateCachedArtwork(asset) ?? "ce_wave.png";
        _titleLabel.Text = asset.Name;
        _metaLabel.Text = $"{_index + 1:N0} / {_assets.Count:N0}  {asset.Extension?.TrimStart('.').ToUpperInvariant()}  {FormatBytes(asset.SizeBytes)}";
        _timeLabel.Text = "00:00 / 00:00";

        var uriString = asset.FileUri ?? asset.ThumbnailUri;
        if (string.IsNullOrWhiteSpace(uriString))
        {
            await DisplayAlertAsync("再生できません", "音声ファイルのURIがありません。", "OK");
            SetPlayIcon(false);
            return;
        }

        try
        {
            var activity = MainActivity.Current ?? throw new InvalidOperationException("Android activity is not ready.");
            var playbackPath = await _mediaSources.GetPlaybackPathAsync(asset);
            if (_disposed || generation != _trackGeneration) return;
            var uri = _mediaSources.IsFilePathForAsset(asset, uriString)
                ? null
                : AndroidUri.Parse(playbackPath) ?? throw new InvalidOperationException("URIを読み取れませんでした。");
            _player = new MediaPlayer();
            _player.Prepared += (_, _) =>
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    if (_player is null || _disposed || generation != _trackGeneration)
                    {
                        return;
                    }

                    _isPrepared = true;
                    _positionSlider.Maximum = Math.Max(1, _player.Duration);
                    _playButton.IsEnabled = true;
                    SetPlayIcon(autoPlay);
                    UpdateTimeLabel();
                    if (autoPlay)
                    {
                        _player.Start();
                    }
                });
            };
            _player.Completion += (_, _) => MainThread.BeginInvokeOnMainThread(async () =>
            {
                if (!_disposed && generation == _trackGeneration) await HandleCompletionAsync();
            });
            if (uri is null)
            {
                _player.SetDataSource(playbackPath);
            }
            else
            {
                _player.SetDataSource(activity, uri);
            }
            _player.PrepareAsync();
        }
        catch (Exception ex)
        {
            if (_disposed || generation != _trackGeneration) return;
            DisposePlayer();
            SetPlayIcon(false);
            _playButton.IsEnabled = true;
            await DisplayAlertAsync("再生できません", ex.Message, "OK");
        }
    }

    private async Task HandleCompletionAsync()
    {
        if (_continuousPlayback && _index < _assets.Count - 1)
        {
            await MoveAsync(1);
            return;
        }

        if (_player is null || !_isPrepared)
        {
            return;
        }

        try
        {
            _player.SeekTo(0);
        }
        catch
        {
            // Ignore player state races at completion.
        }

        _positionSlider.Value = 0;
        SetPlayIcon(false);
        UpdateTimeLabel();
    }

    private async Task ToggleContinuousPlaybackAsync()
    {
        _continuousPlayback = !_continuousPlayback;
        UpdateContinuousButton();

        var state = await _store.LoadAsync();
        state.AudioContinuousPlayback = _continuousPlayback;
        await _store.SaveAsync(state);
    }

    private void UpdateContinuousButton()
    {
        _continuousButton.Text = _continuousPlayback ? "連続 ON" : "連続 OFF";
        ReaderUi.SetSelected(_continuousButton, _continuousPlayback);
    }

    private async Task MoveAsync(int delta)
    {
        if (_assets.Count == 0)
        {
            return;
        }

        var next = Math.Clamp(_index + delta, 0, _assets.Count - 1);
        if (next == _index && delta != 0)
        {
            return;
        }

        _index = next;
        await LoadCurrentAsync(autoPlay: true);
    }

    private void TogglePlayback()
    {
        if (_player is null || !_isPrepared)
        {
            return;
        }

        if (_player.IsPlaying)
        {
            _player.Pause();
            SetPlayIcon(false);
        }
        else
        {
            _player.Start();
            SetPlayIcon(true);
        }
    }

    private void StartPositionTimer()
    {
        Dispatcher.StartTimer(TimeSpan.FromMilliseconds(500), () =>
        {
            if (_disposed)
            {
                return false;
            }

            if (_player is not null && _isPrepared)
            {
                if (!_isSeeking)
                {
                    _positionSlider.Value = Math.Clamp(_player.CurrentPosition, 0, _positionSlider.Maximum);
                }

                SetPlayIcon(_player.IsPlaying);
                UpdateTimeLabel();
            }

            return true;
        });
    }

    private void UpdateTimeLabel()
    {
        if (_player is null || !_isPrepared)
        {
            _timeLabel.Text = "00:00 / 00:00";
            return;
        }

        _timeLabel.Text = $"{FormatTime(_player.CurrentPosition)} / {FormatTime(_player.Duration)}";
        UpdateLyrics(_player.CurrentPosition);
    }

    private async Task LoadLyricsAsync(EagleAsset asset)
    {
        _lyricsLoad?.Cancel(); _lyricsLoad?.Dispose();
        var request = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        _lyricsLoad = request;
        _lyrics = null;
        _lyricPrevious.Text = _lyricCurrent.Text = _lyricNext.Text = "";
        _lyricStatus.Text = "歌詞を読込中…";
        try
        {
            var bytes = await _mediaSources.ReadLyricsAsync(asset, request.Token);
            if (_disposed || _lyricsLoad != request) return;
            _lyrics = bytes is null ? null : LrcLyrics.Parse(bytes);
            _lyricStatus.Text = _lyrics is null ? (asset.LyricsUri is not null ? "歌詞なし · ライブラリ側から保存し直すと取り込めます" : "同じフォルダに同じ名前の .lrc を置くと歌詞を表示します") :
                _lyrics.IsTimed ? "歌詞 · 再生位置に同期" : string.IsNullOrEmpty(_lyrics.PlainText) ? "表示できる歌詞がありません" : "歌詞 · 時刻情報なし";
            UpdateLyrics(_player is not null && _isPrepared ? _player.CurrentPosition : 0);
        }
        catch (Exception ex)
        {
            if (_disposed || _lyricsLoad != request) return;
            _lyricStatus.Text = ex is OperationCanceledException ? "歌詞を取得できませんでした。「歌詞を更新」で再試行できます" : "歌詞: " + ex.Message;
        }
    }

    private void UpdateLyrics(long position)
    {
        if (_lyrics is null) return;
        var words = _lyrics.WindowAt(position);
        if (_lyricCurrent.Text != words.Current) _lyricCurrent.Text = words.Current;
        if (_lyricPrevious.Text != words.Previous) _lyricPrevious.Text = words.Previous;
        if (_lyricNext.Text != words.Next) _lyricNext.Text = words.Next;
    }

    private static Label LyricLabel(double size, string color) => new()
    {
        FontSize = size, TextColor = Color.FromArgb(color), HorizontalTextAlignment = TextAlignment.Center,
        LineBreakMode = LineBreakMode.WordWrap
    };

    private void DisposePlayer()
    {
        _disposed = true;
        _trackGeneration++;
        _lyricsLoad?.Cancel(); _lyricsLoad?.Dispose(); _lyricsLoad = null;
        _isPrepared = false;
        if (_player is null)
        {
            return;
        }

        try
        {
            if (_player.IsPlaying)
            {
                _player.Stop();
            }
        }
        catch
        {
            // Ignore player state races during page navigation.
        }

        _player.Release();
        _player.Dispose();
        _player = null;
    }

    private static string FormatTime(int milliseconds)
    {
        var time = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
        return time.TotalHours >= 1
            ? $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{time.Minutes:00}:{time.Seconds:00}";
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0)
        {
            return string.Empty;
        }

        string[] units = ["B", "KB", "MB", "GB"];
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
