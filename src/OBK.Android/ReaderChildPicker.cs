using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal sealed class ReaderChildPicker : Grid
{
    private readonly ReaderPage reader;
    private readonly Button child = ReaderTheme.Primary(new Button
    {
        WidthRequest = 56, HeightRequest = 56, Padding = 0, CornerRadius = 28,
        FontSize = 16, FontAttributes = FontAttributes.Bold
    });
    private View? groupAvatar;

    internal ReaderChildPicker(ReaderPage reader, Func<Task> open)
    {
        this.reader = reader;
        WidthRequest = HeightRequest = 56;
        HorizontalOptions = LayoutOptions.Start;
        VerticalOptions = LayoutOptions.Center;
        Add(child);
        child.Clicked += async (_, _) => await open();
        Update();
    }

    internal void Update()
    {
        if (groupAvatar is not null) Remove(groupAvatar);
        groupAvatar = null;
        var scope = reader.ScopeAccounts;
        if (scope.Count > 1)
        {
            child.Text = "";
            child.ImageSource = null;
            child.SetAppThemeColor(Button.BackgroundColorProperty, ReaderTheme.Selection, ReaderTheme.DarkSelection);
            groupAvatar = ReaderTheme.GroupAvatar(scope, 56);
            Add(groupAvatar);
            SemanticProperties.SetDescription(child, reader.ShowingAllChildren ? AppStrings.ReaderSelectedAllChildren :
                Localized.Format(AppStrings.ReaderSelectedChild, string.Join(", ", scope.Select(ReaderPage.AccountLabelConverter.Label))));
            return;
        }
        var account = scope.FirstOrDefault();
        var label = account is null ? null : ReaderPage.AccountLabelConverter.Label(account);
        child.Text = label is null ? "" : AvatarPresentation.Initials(label);
        child.ImageSource = label is null ? ImageSource.FromFile("child.png") : null;
        child.FontSize = AvatarPresentation.UseLargeInitial(account, reader.KnownAccounts) ? 24 : 16;
        ReaderTheme.SetAvatarColors(child, account);
        SemanticProperties.SetDescription(child, label is null ? AppStrings.ReaderAccountPickerTitle :
            Localized.Format(AppStrings.ReaderSelectedChild, label));
    }
}
