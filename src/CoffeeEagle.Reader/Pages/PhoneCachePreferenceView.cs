using System.ComponentModel;

namespace CoffeeEagle.Reader.Pages;

internal sealed class PhoneCachePreferenceView : ContentView
{
    private readonly TaskCompletionSource<HashSet<string>?> _completion = new();
    private readonly IReadOnlyList<PhoneCachePreferenceRow> _items;
    private readonly HashSet<string> _excluded;
    private readonly CollectionView _list = new()
    {
        Margin = new Thickness(14, 4, 14, 12),
        ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem,
        SelectionMode = SelectionMode.None,
        ItemTemplate = CreateItemTemplate(),
        EmptyView = new Label { Text = "ファイルがありません", TextColor = ReaderUi.Muted, HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 24) }
    };

    public Task<HashSet<string>?> Completion => _completion.Task;

    public PhoneCachePreferenceView(
        IReadOnlyList<PhoneCachePreferenceItem> items,
        IEnumerable<string> excluded)
    {
        _excluded = new HashSet<string>(excluded, StringComparer.OrdinalIgnoreCase);
        _items = items.Select(item => new PhoneCachePreferenceRow(item, !_excluded.Contains(item.Key))).ToList();
        foreach (var item in _items)
        {
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(PhoneCachePreferenceRow.IsIncluded)) return;
                if (item.IsIncluded) _excluded.Remove(item.Key);
                else _excluded.Add(item.Key);
            };
        }
        BackgroundColor = Colors.Transparent;

        var saved = items.Count(item => item.Status == PhoneCacheStatus.Saved);
        var header = new VerticalStackLayout
        {
            Padding = new Thickness(20, 12, 20, 12), Spacing = 6,
            Children =
            {
                new Label { Text = "端末キャッシュ", TextColor = ReaderUi.Text, FontSize = 22, FontAttributes = FontAttributes.Bold },
                new Label { Text = $"閲覧用ファイルを保存済み  {saved:N0} / {items.Count:N0}件", TextColor = ReaderUi.Accent, FontSize = 15, FontAttributes = FontAttributes.Bold },
                new Label { Text = "チェックは次回更新時の自動保存対象です。外しても保存済みのファイルは残ります。", TextColor = ReaderUi.Muted, FontSize = 13 }
            }
        };
        var search = ReaderUi.Search("ファイルを検索");
        var field = ReaderUi.SearchField(search);
        search.TextChanged += (_, e) => Filter(e.NewTextValue ?? string.Empty);

        var save = ReaderUi.Action("設定を保存", primary: true);
        save.Clicked += (_, _) => Complete(_excluded);
        var cancel = ReaderUi.Action("キャンセル");
        cancel.Clicked += (_, _) => Complete(null);
        var footer = new Grid
        {
            Padding = new Thickness(14, 8),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8,
            Children = { cancel, save }
        };
        Grid.SetColumn(save, 1);
        var root = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) },
            Children = { header, field, _list, footer }
        };
        Grid.SetRow(field, 1);
        Grid.SetRow(_list, 2);
        Grid.SetRow(footer, 3);
        SizeChanged += (_, _) => header.IsVisible = Height >= 370;
        Content = root;
        Filter(string.Empty);
    }

    public void Cancel() => Complete(null);

    private void Filter(string filter)
    {
        var visible = _items.Where(item => string.IsNullOrWhiteSpace(filter)
            || item.Title.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
            || item.Detail.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToList();
        _list.ItemsSource = visible;
    }

    private static DataTemplate CreateItemTemplate() => new(() =>
    {
        var check = new CheckBox { Color = ReaderUi.Accent, VerticalOptions = LayoutOptions.Center };
        check.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(PhoneCachePreferenceRow.IsIncluded), BindingMode.TwoWay));
        var title = new Label { TextColor = Colors.White, FontSize = 14, FontAttributes = FontAttributes.Bold, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation };
        title.SetBinding(Label.TextProperty, nameof(PhoneCachePreferenceRow.Title));
        var status = new Label { FontSize = 12, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation };
        status.SetBinding(Label.TextProperty, nameof(PhoneCachePreferenceRow.Status));
        status.SetBinding(Label.TextColorProperty, nameof(PhoneCachePreferenceRow.StatusColor));
        check.SetBinding(SemanticProperties.DescriptionProperty, nameof(PhoneCachePreferenceRow.CheckLabel));
        var text = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center, Children = { title, status } };
        var row = new Grid
        {
            Padding = new Thickness(8, 6),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 8,
            Children = { check, text }
        };
        Grid.SetColumn(text, 1);
        var panel = ReaderUi.Panel(row, ReaderUi.Raised);
        panel.Margin = new Thickness(0, 0, 0, 6);
        return panel;
    });

    private void Complete(HashSet<string>? excluded) => _completion.TrySetResult(excluded is null ? null : new HashSet<string>(excluded, StringComparer.OrdinalIgnoreCase));
}

internal sealed class PhoneCachePreferenceRow(PhoneCachePreferenceItem item, bool isIncluded) : INotifyPropertyChanged
{
    private bool _isIncluded = isIncluded;
    public string Key => item.Key;
    public string Title => item.Title;
    public string Detail => item.Detail;
    public string CheckLabel => $"{Title} を自動保存";
    public Color StatusColor => item.Status == PhoneCacheStatus.Saved ? ReaderUi.Accent : ReaderUi.Muted;
    public string Status => item.Status switch
    {
        PhoneCacheStatus.Saved => "保存済み",
        PhoneCacheStatus.ThumbnailOnly => "サムネイルのみ",
        PhoneCacheStatus.Unknown => "確認できません",
        _ => "未保存"
    } + (string.IsNullOrWhiteSpace(Detail) || Detail == Title ? "" : $"  ·  {Detail}");

    public bool IsIncluded
    {
        get => _isIncluded;
        set
        {
            if (_isIncluded == value) return;
            _isIncluded = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsIncluded)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
