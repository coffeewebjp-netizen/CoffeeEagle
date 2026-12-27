namespace CoffeeEagle.Reader.Pages;

public sealed partial class BookshelfPage
{
    private sealed record PickerOption(
        string Id,
        string Title,
        string Detail,
        bool IsSelected = false,
        string Eyebrow = "",
        bool IsDestructive = false);


    private sealed class OptionPickerView : ContentView
    {
        private readonly TaskCompletionSource<PickerOption?> _completion = new();
        private readonly IReadOnlyList<PickerOption> _options;
        private readonly VerticalStackLayout _list = new() { Padding = new Thickness(14, 8, 14, 18), Spacing = 8 };
        private readonly string _emptyText;

        public Task<PickerOption?> Completion => _completion.Task;

        public OptionPickerView(string title, string subtitle, IReadOnlyList<PickerOption> options, string searchPlaceholder)
        {
            _options = options;
            _emptyText = title + "がありません";
            BackgroundColor = Colors.Transparent;

            var closeButton = ReaderUi.IconButton("ce_close.png", "閉じる");
            closeButton.Clicked += (_, _) => Complete(null);

            var header = new Grid
            {
                Padding = new Thickness(16, 16, 16, 10),
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto)
                },
                Children =
                {
                    new VerticalStackLayout
                    {
                        Spacing = 2,
                        Children =
                        {
                            new Label { Text = title, TextColor = Colors.White, FontSize = 22, FontAttributes = FontAttributes.Bold },
                            new Label { Text = subtitle, TextColor = ReaderUi.Muted, FontSize = 12 }
                        }
                    },
                    closeButton
                }
            };
            Grid.SetColumn(closeButton, 1);

            var search = ReaderUi.Search(searchPlaceholder);
            var field = ReaderUi.SearchField(search);
            search.TextChanged += (_, e) => Render(e.NewTextValue ?? string.Empty);

            var scroll = new ScrollView { BackgroundColor = Colors.Transparent, Content = _list };
            var root = new Grid
            {
                RowDefinitions =
                {
                    new RowDefinition(GridLength.Auto),
                    new RowDefinition(GridLength.Auto),
                    new RowDefinition(GridLength.Star)
                },
                Children = { header, field, scroll }
            };
            Grid.SetRow(field, 1);
            Grid.SetRow(scroll, 2);
            SizeChanged += (_, _) => header.IsVisible = Height >= 300;
            Content = root;
            Render(string.Empty);
        }

        private void Render(string filter)
        {
            _list.Children.Clear();
            var visibleOptions = _options
                .Where(option => string.IsNullOrWhiteSpace(filter)
                    || option.Title.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
                    || option.Detail.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
                    || option.Eyebrow.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
                .ToList();

            if (visibleOptions.Count == 0)
            {
                _list.Children.Add(new Label
                {
                    Text = _emptyText,
                    TextColor = ReaderUi.Muted,
                    FontSize = 14,
                    HorizontalTextAlignment = TextAlignment.Center,
                    Margin = new Thickness(0, 28, 0, 0)
                });
                return;
            }

            foreach (var option in visibleOptions)
            {
                _list.Children.Add(CreateOptionRow(option));
            }
        }

        private View CreateOptionRow(PickerOption option)
        {
            var title = new Label
            {
                Text = option.Title,
                TextColor = option.IsDestructive ? ReaderUi.Danger : ReaderUi.Text,
                FontSize = 16,
                FontAttributes = FontAttributes.Bold,
                LineBreakMode = LineBreakMode.TailTruncation
            };
            var detail = new Label
            {
                Text = option.Detail,
                MaxLines = 2,
                TextColor = ReaderUi.Muted,
                FontSize = 12,
                LineBreakMode = LineBreakMode.TailTruncation
            };
            var eyebrow = new Label
            {
                Text = option.Eyebrow,
                IsVisible = option.Eyebrow is not ("ライブラリ" or "登録削除"),
                TextColor = option.IsDestructive ? ReaderUi.Danger : option.IsSelected ? ReaderUi.Accent : ReaderUi.Muted,
                FontSize = 11,
                FontAttributes = FontAttributes.Bold,
                LineBreakMode = LineBreakMode.TailTruncation
            };
            var selected = new Label
            {
                Text = option.IsDestructive ? "削除" : option.IsSelected ? "選択中" : string.Empty,
                TextColor = option.IsDestructive ? ReaderUi.Danger : ReaderUi.Accent,
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                VerticalTextAlignment = TextAlignment.Center
            };
            var content = new VerticalStackLayout
            {
                Spacing = 2,
                Children = { eyebrow, title, detail }
            };
            var row = new Grid
            {
                Padding = new Thickness(12, 10, 12, 10),
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto)
                },
                ColumnSpacing = 10,
                Children = { content, selected }
            };
            Grid.SetColumn(selected, 1);

            var border = ReaderUi.Panel(row, option.IsDestructive
                ? ReaderUi.DangerSurface : option.IsSelected ? ReaderUi.Selected : ReaderUi.Raised);
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => Complete(option);
            border.GestureRecognizers.Add(tap);
            return border;
        }

        public void Cancel()
        {
            Complete(null);
        }

        private void Complete(PickerOption? selected)
        {
            _completion.TrySetResult(selected);
        }
    }


}
