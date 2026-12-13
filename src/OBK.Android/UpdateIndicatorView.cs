using Microsoft.Maui.Controls.Shapes;
using OBK.AndroidApp.Localization;

namespace OBK.AndroidApp;

internal sealed class UpdateIndicatorView : Grid
{
    private readonly Button button;
    private readonly Ellipse dot = new()
    {
        WidthRequest = 10, HeightRequest = 10, IsVisible = false, InputTransparent = true,
        HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center,
        Margin = new Thickness(0, 0, 16, 0)
    };

    internal UpdateIndicatorView(Button button, double rightMargin = 16)
    {
        this.button = button;
        dot.Margin = new Thickness(0, 0, rightMargin, 0);
        button.Padding = new Thickness(button.Padding.Left, button.Padding.Top, 36, button.Padding.Bottom);
        dot.SetAppTheme<Brush>(Shape.FillProperty,
            new SolidColorBrush(Color.FromArgb("#B85C00")), new SolidColorBrush(Color.FromArgb("#FFA533")));
        AutomationProperties.SetIsInAccessibleTree(dot, false);
        Add(button);
        Add(dot);
    }

    internal void Update(bool available)
    {
        dot.IsVisible = available;
        SemanticProperties.SetDescription(button, available
            ? $"{button.Text}, {AppStrings.UpdateAvailable}" : button.Text);
    }
}
