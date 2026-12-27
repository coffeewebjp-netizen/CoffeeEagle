using CoffeeEagle.Reader.Models;

namespace CoffeeEagle.Reader.Pages;

public sealed partial class BookshelfPage
{

    private sealed record FolderMenuItem(string DisplayName, EagleFolder Folder, int Depth, int Count);


    private sealed record PickerOption(
        string Id,
        string Title,
        string Detail,
        bool IsSelected = false,
        string Eyebrow = "",
        int Depth = 0,
        bool IsDestructive = false);


    private sealed record TagCount(string Name, int Count);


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
                IsVisible = option.Eyebrow is not ("フォルダ" or "ライブラリ" or "登録削除"),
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
                Padding = new Thickness(12 + Math.Min(option.Depth, 8) * 16, 10, 12, 10),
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


    private sealed class TagPopupView : ContentView
    {
        private readonly TaskCompletionSource<List<string>?> _completion = new();
        private readonly HashSet<string> _selected;
        private readonly IReadOnlyList<TagCount> _tags;
        private readonly VerticalStackLayout _list = new() { Padding = new Thickness(14, 8, 14, 12), Spacing = 8 };
        private readonly Label _selectedLabel = new()
        {
            TextColor = ReaderUi.Muted,
            FontSize = 12,
            VerticalTextAlignment = TextAlignment.Center
        };

        public Task<List<string>?> Completion => _completion.Task;

        public TagPopupView(IReadOnlyList<TagCount> tags, IEnumerable<string> selectedTags, int assetCount)
        {
            _tags = tags;
            _selected = new HashSet<string>(selectedTags, StringComparer.CurrentCultureIgnoreCase);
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
                            new Label { Text = "タグ", TextColor = Colors.White, FontSize = 22, FontAttributes = FontAttributes.Bold },
                            new Label { Text = $"複数選択  ·  全{assetCount:N0}件", TextColor = ReaderUi.Muted, FontSize = 12 }
                        }
                    },
                    closeButton
                }
            };
            Grid.SetColumn(closeButton, 1);

            var search = ReaderUi.Search("タグを検索");
            var field = ReaderUi.SearchField(search);
            search.TextChanged += (_, e) => Render(e.NewTextValue ?? string.Empty);

            var clearButton = ReaderUi.Action("クリア");
            clearButton.Clicked += (_, _) =>
            {
                _selected.Clear();
                Render(search.Text ?? string.Empty);
            };
            var doneButton = ReaderUi.Action("完了", primary: true);
            doneButton.Clicked += (_, _) => Complete(_selected.OrderBy(tag => tag, StringComparer.CurrentCultureIgnoreCase).ToList());

            var footer = new Grid
            {
                Padding = new Thickness(14, 10),
                BackgroundColor = ReaderUi.Surface,
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto),
                    new ColumnDefinition(GridLength.Auto)
                },
                ColumnSpacing = 8,
                Children = { _selectedLabel, clearButton, doneButton }
            };
            Grid.SetColumn(clearButton, 1);
            Grid.SetColumn(doneButton, 2);

            var scroll = new ScrollView { BackgroundColor = Colors.Transparent, Content = _list };
            var root = new Grid
            {
                RowDefinitions =
                {
                    new RowDefinition(GridLength.Auto),
                    new RowDefinition(GridLength.Auto),
                    new RowDefinition(GridLength.Star),
                    new RowDefinition(GridLength.Auto)
                },
                Children = { header, field, scroll, footer }
            };
            Grid.SetRow(field, 1);
            Grid.SetRow(scroll, 2);
            Grid.SetRow(footer, 3);
            SizeChanged += (_, _) => header.IsVisible = Height >= 300;
            Content = root;
            Render(string.Empty);
        }

        private void Render(string filter)
        {
            _list.Children.Clear();
            var visibleTags = _tags
                .Where(tag => string.IsNullOrWhiteSpace(filter) || tag.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
                .ToList();
            foreach (var tag in visibleTags)
            {
                _list.Children.Add(CreateTagRow(tag));
            }

            if (visibleTags.Count == 0)
            {
                _list.Children.Add(new Label
                {
                    Text = "タグがありません",
                    TextColor = ReaderUi.Muted,
                    FontSize = 14,
                    HorizontalTextAlignment = TextAlignment.Center,
                    Margin = new Thickness(0, 28, 0, 0)
                });
            }

            UpdateSelectedLabel();
        }

        private View CreateTagRow(TagCount tag)
        {
            var isSelected = _selected.Contains(tag.Name);
            var checkBox = new CheckBox
            {
                IsChecked = isSelected,
                Color = ReaderUi.Accent,
                VerticalOptions = LayoutOptions.Center
            };
            var name = new Label
            {
                Text = tag.Name,
                TextColor = Colors.White,
                FontSize = 16,
                FontAttributes = FontAttributes.Bold,
                VerticalTextAlignment = TextAlignment.Center,
                LineBreakMode = LineBreakMode.TailTruncation
            };
            var count = new Label
            {
                Text = tag.Count.ToString("N0"),
                TextColor = ReaderUi.Muted,
                FontSize = 13,
                VerticalTextAlignment = TextAlignment.Center,
                HorizontalTextAlignment = TextAlignment.End
            };
            checkBox.CheckedChanged += (_, e) =>
            {
                if (e.Value)
                {
                    _selected.Add(tag.Name);
                }
                else
                {
                    _selected.Remove(tag.Name);
                }

                UpdateSelectedLabel();
            };

            var row = new Grid
            {
                Padding = new Thickness(8, 4, 16, 4),
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Auto),
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto)
                },
                ColumnSpacing = 10,
                Children = { checkBox, name, count }
            };
            Grid.SetColumn(name, 1);
            Grid.SetColumn(count, 2);
            var border = ReaderUi.Panel(row, isSelected ? ReaderUi.Selected : ReaderUi.Raised);
            checkBox.CheckedChanged += (_, e) =>
                border.BackgroundColor = e.Value ? ReaderUi.Selected : ReaderUi.Raised;
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => checkBox.IsChecked = !checkBox.IsChecked;
            border.GestureRecognizers.Add(tap);
            return border;
        }

        private void UpdateSelectedLabel()
        {
            _selectedLabel.Text = _selected.Count == 0 ? "タグ未選択" : $"{_selected.Count:N0}件選択中";
        }

        public void Cancel()
        {
            Complete(null);
        }

        private void Complete(List<string>? selectedTags)
        {
            _completion.TrySetResult(selectedTags);
        }
    }
}
