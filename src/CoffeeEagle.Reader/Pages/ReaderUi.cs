using Microsoft.Maui.Controls.Shapes;

namespace CoffeeEagle.Reader.Pages;

internal static class ReaderUi
{
    public static readonly Color Canvas = Color.FromArgb("#0D1016");
    public static readonly Color Surface = Color.FromArgb("#171C25");
    public static readonly Color Raised = Color.FromArgb("#242B38");
    public static readonly Color Text = Color.FromArgb("#F3F6FC");
    public static readonly Color Muted = Color.FromArgb("#ABB7CA");
    public static readonly Color Accent = Color.FromArgb("#91D5FF");
    public static readonly Color Ink = Color.FromArgb("#092339");
    public static readonly Color Selected = Color.FromArgb("#1B3A54");
    public static readonly Color Danger = Color.FromArgb("#FFADB3");
    public static readonly Color DangerSurface = Color.FromArgb("#3C222C");

    public static Border Panel(View content, Color background, double radius = 16) => new()
    {
        Content = content, StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = radius },
        BackgroundColor = background
    };

    public static Button Action(string label, bool primary = false, string? icon = null)
    {
        var button = new Button
        {
            Text = label, FontSize = 14, FontAttributes = FontAttributes.Bold,
            TextColor = primary ? Ink : Text,
            BackgroundColor = primary ? Accent : Raised,
            CornerRadius = 24, MinimumHeightRequest = 48,
            Padding = new Thickness(14, 6),
            LineBreakMode = LineBreakMode.TailTruncation
        };
        if (icon is not null)
        {
            button.ImageSource = icon;
            button.ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 6);
        }
        return button;
    }

    public static ImageButton IconButton(string icon, string description, int size = 48)
    {
        var button = new ImageButton
        {
            Source = icon, Aspect = Aspect.AspectFit,
            WidthRequest = size, HeightRequest = size,
            Padding = (size - 24) / 2, CornerRadius = size / 2,
            BackgroundColor = Colors.Transparent,
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center
        };
        SemanticProperties.SetDescription(button, description);
        return button;
    }

    public static SearchBar Search(string placeholder) => new()
    {
        Placeholder = placeholder, TextColor = Text,
        FontSize = 15, PlaceholderColor = Muted,
        CancelButtonColor = Accent, BackgroundColor = Colors.Transparent,
        MinimumHeightRequest = 48
    };

    public static Border SearchField(SearchBar search)
    {
        var field = Panel(search, Raised, 24);
        field.Margin = new Thickness(16, 0, 16, 8);
        field.Padding = new Thickness(4, 0);
        return field;
    }

    public static void SetSelected(Button button, bool selected)
    {
        button.TextColor = selected ? Accent : Text;
        button.BackgroundColor = selected ? Selected : Raised;
    }
}
