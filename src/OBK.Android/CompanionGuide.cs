using Google.Android.Material.BottomSheet;
using Microsoft.Maui.Platform;
using OBK.AndroidApp.Localization;

namespace OBK.AndroidApp;

internal static class CompanionGuide
{
    private const string ReleasePage = "https://github.com/iricigor/OBK/releases/latest";

    internal static Button Link(Page owner)
    {
        var link = ReaderTheme.StartAlignedButton(new Button { Text = AppStrings.CompanionGet, LineBreakMode = LineBreakMode.WordWrap, MinimumHeightRequest = 48 });
        link.Clicked += (_, _) => Show(owner);
        return link;
    }

    private static void Show(Page owner)
    {
        var context = owner.Handler!.MauiContext!;
        var sheet = new BottomSheetDialog(Platform.CurrentActivity!);
        var heading = new Label { Text = AppStrings.CompanionGet, FontSize = 20, FontAttributes = FontAttributes.Bold };
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
        var copy = new Button { Text = AppStrings.CompanionCopy };
        var open = ReaderTheme.Primary(new Button { Text = AppStrings.CompanionOpen, LineBreakMode = LineBreakMode.WordWrap });
        var close = ReaderTheme.Subtle(new Button { Text = AppStrings.AlertOkButton });
        var status = ReaderTheme.Metadata(new Label { IsVisible = false });
        void Notify(string text)
        {
            status.Text = text;
            status.IsVisible = true;
            SemanticScreenReader.Default.Announce(text);
        }
        copy.Clicked += async (_, _) =>
        {
            try
            {
                await Clipboard.Default.SetTextAsync(ReleasePage);
                Notify(AppStrings.CompanionCopied);
            }
            catch (Exception error) when (error is FeatureNotSupportedException or FeatureNotEnabledException or PermissionException)
            {
                Notify(AppStrings.CompanionCopyFailed);
            }
        };
        open.Clicked += async (_, _) =>
        {
            try
            {
                if (!await Browser.Default.OpenAsync(new Uri(ReleasePage), BrowserLaunchMode.External))
                    Notify(AppStrings.ErrorNoAppForLink);
            }
            catch (Exception error) when (error is FeatureNotSupportedException or global::Android.Content.ActivityNotFoundException)
            {
                Notify(AppStrings.ErrorNoAppForLink);
            }
        };
        close.Clicked += (_, _) => sheet.Dismiss();
        var body = new VerticalStackLayout
        {
            Padding = 20, Spacing = 12, Children =
            {
                heading, new Label { Text = AppStrings.CompanionSteps }, new Label { Text = ReleasePage },
                copy, open, status, close
            }
        };
        body.SetAppThemeColor(VisualElement.BackgroundColorProperty, ReaderTheme.Surface, ReaderTheme.DarkSurface);
        var scroll = ReaderTheme.Apply(new ScrollView { Content = body });
        sheet.SetContentView(scroll.ToPlatform(context));
        sheet.DismissEvent += (_, _) => scroll.DisconnectHandlers();
        sheet.Behavior.State = BottomSheetBehavior.StateExpanded;
        sheet.Show();
    }
}
