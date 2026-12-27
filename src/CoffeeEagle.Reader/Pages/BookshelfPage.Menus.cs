using CoffeeEagle.Reader.Services;

namespace CoffeeEagle.Reader.Pages;

public sealed partial class BookshelfPage
{

    private async Task ShowPhoneCachePreferencesAsync()
    {
        var library = _activeLibrary;
        if (library is null)
        {
            await DisplayAlertAsync("ライブラリがありません", "先にキャッシュしたいEAGLEライブラリを登録してください。", "OK");
            return;
        }

        if (_isBusy || _activeSheetCancel is not null) return;
        List<PhoneCachePreferenceItem> items;
        SetBusy(true, "端末の保存状況を確認中…");
        try
        {
            items = await Task.Run(() => PhoneCachePreferenceItem.Snapshot(library.Assets,
                (asset, uri) => _phoneCache.TryGetCachedPath(asset, uri, out _)));
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("保存状況を確認できませんでした", ex.Message, "OK");
            return;
        }
        finally
        {
            SetBusy(false);
        }
        if (_activeLibrary != library || Navigation.NavigationStack.LastOrDefault() != this) return;
        var popup = new PhoneCachePreferenceView(items, library.PhoneCacheExcludedSourceInfoIds);
        var excluded = await ShowBottomSheetAsync(popup, popup.Completion, popup.Cancel);
        if (excluded is null) return;

        var previousExcluded = library.PhoneCacheExcludedSourceInfoIds;
        library.PhoneCacheExcludedSourceInfoIds = excluded
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        try
        {
            await SaveStateAsync();
        }
        catch (Exception ex)
        {
            library.PhoneCacheExcludedSourceInfoIds = previousExcluded;
            await DisplayAlertAsync(
                "設定を保存できませんでした",
                $"端末キャッシュの除外設定は変更されていません。再試行してください。\n{ex.Message}",
                "OK");
        }
    }

    private async Task ShowFiltersAsync(bool showTags)
    {
        if (_isBusy || _activeSheetCancel is not null) return;
        if (_galleryFilter is not { } filter)
        {
            await AddLibraryAsync();
            return;
        }
        _searchBar.Unfocus();
        var original = GallerySelection.From(_state);
        var popup = new GalleryFilterView(filter, original, _state.SearchText, showTags, _imageSources);
        var selection = await ShowBottomSheetAsync(popup, popup.Completion, popup.Cancel);
        if (selection is null || _activeLibrary != filter.Library) return;

        selection.ApplyTo(_state);
        try
        {
            await SaveStateAsync();
        }
        catch (Exception ex)
        {
            original.ApplyTo(_state);
            await DisplayAlertAsync("絞り込みを保存できませんでした", ex.Message, "OK");
            return;
        }
        RefreshVisibleAssets();
    }


    private Task<PickerOption?> ShowOptionPickerAsync(
        string title,
        string subtitle,
        IReadOnlyList<PickerOption> options,
        string searchPlaceholder)
    {
        var popup = new OptionPickerView(title, subtitle, options, searchPlaceholder);
        return ShowBottomSheetAsync(popup, popup.Completion, popup.Cancel);
    }


    private async Task<TResult?> ShowBottomSheetAsync<TResult>(
        View popup,
        Task<TResult?> completion,
        Action cancel)
    {
        if (Content is not Grid root)
        {
            return default;
        }

        if (_activeSheetCancel is not null) return default;
        _activeSheetCancel = cancel;
        var backdrop = new Grid
        {
            BackgroundColor = Color.FromArgb("#99040810"),
            InputTransparent = false
        };
        var grip = new BoxView
        {
            Color = Color.FromArgb("#657087"), CornerRadius = 2, WidthRequest = 38,
            HeightRequest = 4, HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 10, 0, 0)
        };
        var sheet = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
        sheet.Add(grip);
        sheet.Add(popup, 0, 1);
        var panel = ReaderUi.Panel(sheet, ReaderUi.Surface, 26);
        panel.VerticalOptions = LayoutOptions.End;
        panel.MaximumWidthRequest = 640;
        panel.Margin = new Thickness(6, 0, 6, 6);

        var overlay = new Grid
        {
            Opacity = 0,
            InputTransparent = false,
            Children = { backdrop, panel }
        };
        Grid.SetRowSpan(overlay, Math.Max(1, root.RowDefinitions.Count));
        overlay.ZIndex = 1000;

        var backdropTap = new TapGestureRecognizer();
        backdropTap.Tapped += (_, _) => cancel();
        backdrop.GestureRecognizers.Add(backdropTap);

        TResult? result = default;
        overlay.SizeChanged += (_, _) =>
        {
            if (overlay.Height > 0)
                panel.HeightRequest = Math.Min(760, Math.Min(Math.Max(1, overlay.Height - 12), Math.Max(500, overlay.Height * 0.84)));
        };
        root.Children.Add(overlay);
        panel.TranslationY = 32;
        try
        {
            await Task.WhenAll(
                overlay.FadeToAsync(1, 140, Easing.CubicOut),
                panel.TranslateToAsync(0, 0, 180, Easing.CubicOut));

            result = await completion;

            await Task.WhenAll(
                overlay.FadeToAsync(0, 120, Easing.CubicIn),
                panel.TranslateToAsync(0, 32, 120, Easing.CubicIn));
        }
        finally
        {
            root.Children.Remove(overlay);
            if (ReferenceEquals(_activeSheetCancel, cancel))
            {
                _activeSheetCancel = null;
            }
        }

        return result;
    }
}
