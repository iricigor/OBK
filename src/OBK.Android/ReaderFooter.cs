using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal sealed class ReaderFooter : Grid
{
    private readonly ContentPage owner;
    private readonly Label status;
    private readonly ImageButton help = ReaderTheme.Icon("help", SharedStrings.HelpMenuName);
    private global::Android.Widget.PopupMenu? helpMenu;
    internal Button Language { get; }

    internal ReaderFooter(ContentPage owner, Label status, ActivityIndicator progress)
    {
        this.owner = owner;
        this.status = status;
        Language = LanguageToolbar.CreateButton(owner);
        Padding = new Thickness(16, 8);
        ColumnSpacing = 8;
        ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto), new(48)];
        progress.WidthRequest = progress.HeightRequest = 24;
        Add(progress);
        this.Add(status, 1);
        this.Add(Language, 2);
        this.Add(help, 3);
        ToolTipProperties.SetText(help, SharedStrings.HelpMenuName);
        SemanticProperties.SetHint(help, SharedStrings.HelpMenuHint);
        help.Clicked += (_, _) => OpenHelpMenu();
    }

    internal void DismissHelp() => helpMenu?.Dismiss();

    private void OpenHelpMenu()
    {
        if (helpMenu is not null)
        {
            helpMenu.Dismiss();
            return;
        }
        if (help.Handler?.PlatformView is not global::Android.Views.View anchor)
            throw new InvalidOperationException("The help button has no Android view.");
        var theme = Application.Current!.RequestedTheme == AppTheme.Dark
            ? global::Android.Resource.Style.ThemeMaterial
            : global::Android.Resource.Style.ThemeMaterialLight;
        var context = new global::Android.Views.ContextThemeWrapper(anchor.Context, theme);
        var popup = new global::Android.Widget.PopupMenu(context, anchor, global::Android.Views.GravityFlags.Right);
        var items = popup.Menu ?? throw new InvalidOperationException("The help menu has no items collection.");
        using var guideTitle = new Java.Lang.String(SharedStrings.HelpGetHelp);
        using var feedbackTitle = new Java.Lang.String(SharedStrings.HelpFeedback);
        var guide = items.Add(0, 1, 0, guideTitle) ??
            throw new InvalidOperationException("The help action could not be created.");
        guide.SetContentDescription(SharedStrings.HelpGetHelp + ". " + SharedStrings.HelpAndroidGuide);
        var feedback = items.Add(0, 2, 1, feedbackTitle) ??
            throw new InvalidOperationException("The feedback action could not be created.");
        feedback.SetContentDescription(SharedStrings.HelpFeedback + ". " + SharedStrings.HelpFeedbackDescription);
        popup.MenuItemClick += async (_, args) =>
        {
            var link = args.Item?.ItemId switch
            {
                1 => HelpLinks.AndroidGuide,
                2 => HelpLinks.Feedback,
                _ => throw new InvalidOperationException("Unknown help menu action.")
            };
            await OpenHelpLinkAsync(link);
        };
        popup.DismissEvent += (_, _) => helpMenu = null;
        helpMenu = popup;
        popup.Show();
    }

    private async Task OpenHelpLinkAsync(string link)
    {
        help.IsEnabled = false;
        try
        {
            if (!await Browser.OpenAsync(new Uri(link), BrowserLaunchMode.External))
                throw new ObkException(SharedStrings.HelpBrowserFailed);
        }
        catch (Exception error) when (error is ObkException or FeatureNotSupportedException or
            global::Android.Content.ActivityNotFoundException or Java.Lang.SecurityException)
        {
            status.Text = SharedStrings.HelpBrowserFailed;
            await owner.DisplayAlertAsync(AppStrings.ReaderOperationFailedAlertTitle, SharedStrings.HelpBrowserFailed, AppStrings.AlertOkButton);
        }
        finally { help.IsEnabled = true; }
    }
}
