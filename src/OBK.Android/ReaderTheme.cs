using Microsoft.Maui.Controls.Shapes;
using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal static class ReaderTheme
{
    internal static bool AnimationsEnabled => global::Android.Provider.Settings.Global.GetFloat(
        Platform.AppContext.ContentResolver, global::Android.Provider.Settings.Global.AnimatorDurationScale, 1) > 0;
    internal static readonly Color Foreground = Color.FromArgb("#1A1A1A");
    internal static readonly Color DarkForeground = Colors.White;
    internal static readonly Color Selection = Color.FromArgb("#EAEFF5");
    internal static readonly Color DarkSelection = Color.FromArgb("#1B2129");
    internal static readonly Color OpenedForeground = Color.FromArgb("#3A3A3A");
    internal static readonly Color DarkOpenedForeground = Color.FromArgb("#D6D6D6");
    private static readonly Color Secondary = Color.FromArgb("#616161");
    private static readonly Color DarkSecondary = Color.FromArgb("#A6A6A6");
    internal static readonly Color Surface = Colors.White;
    internal static readonly Color DarkSurface = Color.FromArgb("#2B2B2B");
    internal static readonly Color AlternateSurface = Color.FromArgb("#F5F7FA");
    internal static readonly Color DarkAlternateSurface = Color.FromArgb("#30343A");
    internal static readonly Color MessageHeaderSurface = Color.FromArgb("#DFEAF5");
    internal static readonly Color DarkMessageHeaderSurface = Color.FromArgb("#20364A");
    internal static readonly Color MessageHeaderSecondary = Color.FromArgb("#3B5873");
    internal static readonly Color DarkMessageHeaderSecondary = Color.FromArgb("#CBDDEB");
    internal static readonly Color AttachmentSurface = Color.FromArgb("#F5F7FA");
    internal static readonly Color DarkAttachmentSurface = Color.FromArgb("#242424");
    internal static readonly Color RelatedSurface = Color.FromArgb("#EBF3FC");
    internal static readonly Color DarkRelatedSurface = Color.FromArgb("#354D62");
    internal static readonly Color RelatedStroke = Color.FromArgb("#547C9F");
    internal static readonly Color DarkRelatedStroke = Color.FromArgb("#91ADC3");
    internal static readonly Color RelatedLink = Color.FromArgb("#095EA8");
    internal static readonly Color DarkRelatedLink = Color.FromArgb("#4CC2FF");
    internal static readonly Color Stroke = Color.FromArgb("#E5E5E5");
    internal static readonly Color DarkStroke = Color.FromArgb("#808080");
    internal static readonly Color Accent = Color.FromArgb("#0F6CBD");
    internal static readonly Color DarkAccent = Color.FromArgb("#4CC2FF");
    internal static readonly Color StatusGood = Color.FromArgb("#107C10");
    internal static readonly Color DarkStatusGood = Color.FromArgb("#6CCB5F");
    internal static readonly Color Danger = Color.FromArgb("#C42B1C");
    internal static readonly Color DarkDanger = Color.FromArgb("#FF9E8A");
    internal static readonly Color DangerSurface = Color.FromArgb("#FDE7E9");
    internal static readonly Color DarkDangerSurface = Color.FromArgb("#442726");
    internal static readonly Color DisabledForeground = Color.FromArgb("#8A8A8A");
    internal static readonly Color DarkDisabledForeground = Color.FromArgb("#7A7A7A");
    internal static readonly Color DrawerSurface = Color.FromArgb("#FAFBFD");
    internal static readonly Color DarkDrawerSurface = Color.FromArgb("#111A24");
    // Darker than the section tints so the selected row stays distinct inside every section.
    internal static readonly Color DrawerSelection = Color.FromArgb("#CFE0F2");
    internal static readonly Color DarkDrawerSelection = Color.FromArgb("#2E4A64");
    internal static readonly Color DrawerAccent = Color.FromArgb("#095EA8");
    internal static readonly Color DarkDrawerAccent = Color.FromArgb("#4CC2FF");

    internal readonly record struct DrawerSectionColors(
        string Rail, string Heading, string Tint, string DarkRail, string DarkHeading, string DarkTint);

    internal static readonly DrawerSectionColors ChildrenSection =
        new("#426584", "#426584", "#EAF1F7", "#8CAFD0", "#8CAFD0", "#1B2C3D");
    internal static readonly DrawerSectionColors SchoolSection =
        new("#647C92", "#4F6378", "#F0F3F6", "#AEC0D0", "#AEC0D0", "#202D38");
    internal static readonly DrawerSectionColors ApplicationSection =
        new("#394D65", "#394D65", "#E8EDF4", "#8A9DB9", "#A3B4CE", "#202737");
    internal static readonly (string LightBackground, string LightText, string DarkBackground, string DarkText)[] AvatarColors =
    [
        ("#E0F2F1", "#00695C", "#163835", "#4DD0E1"),
        ("#E8EAF6", "#3949AB", "#232A4D", "#9FA8FF"),
        ("#F3E5F5", "#7B1FA2", "#3A2440", "#E1A6F0"),
        ("#FDE7E2", "#B3412B", "#43251F", "#FF9E8A"),
        ("#FFF3D6", "#8A5A00", "#3D3016", "#FBBF24"),
        ("#DDF3E4", "#1B7A3E", "#17372A", "#6EE7A0")
    ];

    public static void SetAvatarColors(Button button, Login? account)
    {
        if (account is null)
        {
            button.SetAppThemeColor(Button.BackgroundColorProperty, Colors.Transparent, Colors.Transparent);
            button.SetAppThemeColor(Button.TextColorProperty, Accent, DarkAccent);
            return;
        }
        var colors = AvatarColors[AvatarPresentation.PaletteIndex(account.Url + "|" + account.Username)];
        button.SetAppThemeColor(Button.BackgroundColorProperty, Color.FromArgb(colors.LightBackground), Color.FromArgb(colors.DarkBackground));
        button.SetAppThemeColor(Button.TextColorProperty, Color.FromArgb(colors.LightText), Color.FromArgb(colors.DarkText));
    }

    public static Border AccountAvatar(Login login, IReadOnlyList<Login> known, bool compact = false)
    {
        var letter = new Label
        {
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center
        };
        var border = new Border
        {
            Content = letter, WidthRequest = compact ? 40 : 48, HeightRequest = compact ? 40 : 48, StrokeThickness = 0,
            VerticalOptions = LayoutOptions.Start, StrokeShape = new RoundRectangle { CornerRadius = compact ? 20 : 24 }
        };
        StyleAvatar(border, letter, login, known, compact ? 20 : 24);
        return border;
    }

    /// <summary>Applies a child's stable initials and palette to an existing avatar circle.</summary>
    public static void StyleAvatar(Border border, Label letter, Login login, IReadOnlyList<Login> known, double largeSize)
    {
        var colors = AvatarColors[AvatarPresentation.PaletteIndex(login.Url + "|" + login.Username)];
        letter.Text = AvatarPresentation.Initials(ReaderPage.AccountLabelConverter.Label(login));
        letter.FontSize = AvatarPresentation.UseLargeInitial(login, known) ? largeSize : Math.Min(16, largeSize);
        letter.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb(colors.LightText), Color.FromArgb(colors.DarkText));
        border.SetAppThemeColor(VisualElement.BackgroundColorProperty, Color.FromArgb(colors.LightBackground), Color.FromArgb(colors.DarkBackground));
    }

    /// <summary>Overlapping avatars of up to three children inside one circle, for the all-children scope.</summary>
    public static Grid GroupAvatar(IReadOnlyList<Login> known, double size)
    {
        var group = new Grid { WidthRequest = size, HeightRequest = size, InputTransparent = true };
        var positions = GroupAvatarPositions(known.Count);
        foreach (var (login, position) in known.Take(3).Zip(positions))
        {
            var letter = new Label
            {
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center
            };
            var avatar = new Border
            {
                Content = letter, WidthRequest = size*position.Size, HeightRequest = size*position.Size, StrokeThickness = 0,
                HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start,
                Margin = new Thickness(size*position.X, size*position.Y, 0, 0),
                StrokeShape = new RoundRectangle { CornerRadius = size*position.Size/2 }
            };
            StyleAvatar(avatar, letter, login, known, Math.Round(size*position.Size*0.5));
            letter.FontSize = Math.Round(size*position.Size*0.5);
            group.Add(avatar);
        }
        return group;
    }

    internal static (double X, double Y, double Size)[] GroupAvatarPositions(int count) => count == 2
        ? [(0.06, 0.14, 0.55), (0.39, 0.30, 0.55)]
        : [(0.05, 0.11, 0.47), (0.48, 0.11, 0.47), (0.27, 0.48, 0.47)];

    public static Border Badge(int count)
    {
        var text = new Label
        {
            Text = count.ToString(LanguageSettings.Culture), FontSize = 12, FontAttributes = FontAttributes.Bold,
            TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center
        };
        var badge = new Border
        {
            Content = text, MinimumWidthRequest = 22, HeightRequest = 22, Padding = new Thickness(7, 0), StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 11 }, InputTransparent = true,
            HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(0, 0, 12, 0),
            IsVisible = count > 0
        };
        badge.SetAppThemeColor(VisualElement.BackgroundColorProperty, Accent, Color.FromArgb("#0F6CBD"));
        AutomationProperties.SetIsInAccessibleTree(badge, false);
        return badge;
    }

    public static Button Chip(string label, bool selected, EventHandler select)
    {
        var chip = new Button
        {
            Text = label, CornerRadius = 20, BorderWidth = 1, Padding = new Thickness(14, 0),
            FontAttributes = selected ? FontAttributes.Bold : FontAttributes.None, Margin = new Thickness(0, 0, 8, 8)
        };
        chip.SetAppThemeColor(VisualElement.BackgroundColorProperty, selected ? Selection : Surface, selected ? DarkSelection : DarkSurface);
        chip.SetAppThemeColor(Button.TextColorProperty, selected ? Accent : Foreground, selected ? DarkAccent : DarkForeground);
        chip.SetAppThemeColor(Button.BorderColorProperty, selected ? Accent : Stroke, selected ? DarkAccent : DarkStroke);
        SemanticProperties.SetDescription(chip, selected ? Localized.Format(AppStrings.ReaderOptionSelected, label) : label);
        chip.Clicked += select;
        return chip;
    }

    /// <summary>A rounded single-choice control; each option is one tap and announces its selected state.</summary>
    public static Border Segmented(IReadOnlyList<string> labels, int selected, Action<int> changed)
    {
        var grid = new Grid { ColumnSpacing = 0, Padding = 3 };
        var buttons = new List<Button>();
        void Update()
        {
            for (var index = 0; index < buttons.Count; index++)
            {
                var on = index == selected;
                buttons[index].FontAttributes = on ? FontAttributes.Bold : FontAttributes.None;
                buttons[index].SetAppThemeColor(VisualElement.BackgroundColorProperty, on ? Selection : Surface, on ? DarkSelection : DarkSurface);
                buttons[index].SetAppThemeColor(Button.TextColorProperty, on ? Accent : Foreground, on ? DarkAccent : DarkForeground);
                SemanticProperties.SetDescription(buttons[index], on ? Localized.Format(AppStrings.ReaderOptionSelected, labels[index]) : labels[index]);
            }
        }
        for (var index = 0; index < labels.Count; index++)
        {
            var option = index;
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var button = new Button
            {
                Text = labels[index], CornerRadius = 20, BorderWidth = 0, Padding = new Thickness(4, 0),
                LineBreakMode = LineBreakMode.TailTruncation, MinimumHeightRequest = 42
            };
            button.Clicked += (_, _) =>
            {
                if (selected == option) return;
                selected = option;
                Update();
                changed(option);
            };
            buttons.Add(button);
            grid.Add(button, index);
        }
        Update();
        var border = new Border { Content = grid, StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 24 } };
        border.SetAppThemeColor(VisualElement.BackgroundColorProperty, Surface, DarkSurface);
        border.SetAppTheme<Brush>(Border.StrokeProperty, new SolidColorBrush(Stroke), new SolidColorBrush(DarkStroke));
        return border;
    }

    public static VerticalStackLayout AccountDetails(Login login, Login? active, bool compact = false, bool drawer = false)
    {
        var title = new Label
        {
            Text = ReaderPage.AccountLabelConverter.Label(login), FontSize = compact ? 15 : 18,
            FontAttributes = FontAttributes.Bold, MaxLines = compact ? 1 : -1,
            LineBreakMode = compact ? LineBreakMode.TailTruncation : LineBreakMode.WordWrap
        };
        var heading = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
        heading.Add(title);
        if (active?.Url == login.Url && active.Username == login.Username)
        {
            var current = new Label { Text = AppStrings.AccountsActive, FontSize = compact ? 12 : 13, VerticalOptions = LayoutOptions.Center };
            current.SetAppThemeColor(Label.TextColorProperty, drawer ? DrawerAccent : Accent, drawer ? DarkDrawerAccent : DarkAccent);
            heading.Add(current, 1);
        }
        var details = new VerticalStackLayout { Spacing = compact ? 2 : 4, VerticalOptions = LayoutOptions.Center };
        details.Add(heading);
        if (!string.IsNullOrWhiteSpace(login.SchoolName))
            details.Add(Metadata(new Label
            {
                Text = login.SchoolName, FontSize = compact ? 12 : 13, MaxLines = compact ? 1 : -1,
                LineBreakMode = compact ? LineBreakMode.TailTruncation : LineBreakMode.WordWrap
            }));
        if (!compact)
            details.Add(Metadata(new Label { Text = login.Username }));
        return details;
    }

    public static Grid AccountChoice(Login login, IReadOnlyList<Login> known, Login? active, EventHandler select,
        bool compact = false, int newCount = 0, bool drawer = false)
    {
        var avatar = AccountAvatar(login, known, compact);
        avatar.VerticalOptions = LayoutOptions.Center;
        var isActive = active?.Url == login.Url && active.Username == login.Username;
        var description = string.Join(", ", new[]
        {
            ReaderPage.AccountLabelConverter.Label(login), login.SchoolName, login.Username,
            isActive ? AppStrings.AccountsActive : null,
            newCount > 0 ? Localized.Format(AppStrings.ReaderNewCount, newCount) : null
        }.Where(text => !string.IsNullOrWhiteSpace(text)));
        return Choice(avatar, AccountDetails(login, active, compact, drawer), description, isActive, newCount, select, compact, drawer);
    }

    public static Grid AllChildrenChoice(IReadOnlyList<Login> known, bool active, int newCount, EventHandler select,
        bool drawer = false)
    {
        var avatar = GroupAvatar(known, 40);
        avatar.VerticalOptions = LayoutOptions.Center;
        var title = new Label
        {
            Text = AppStrings.ReaderAllChildren, FontSize = 15, FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation
        };
        if (active) title.SetAppThemeColor(Label.TextColorProperty, drawer ? DrawerAccent : Accent, drawer ? DarkDrawerAccent : DarkAccent);
        var description = string.Join(", ", new[]
        {
            AppStrings.ReaderAllChildren, active ? AppStrings.AccountsActive : null,
            newCount > 0 ? Localized.Format(AppStrings.ReaderNewCount, newCount) : null
        }.Where(text => text is not null));
        return Choice(avatar, title, description, active, newCount, select, compact: true, drawer);
    }

    private static Grid Choice(View avatar, View details, string description, bool active, int newCount,
        EventHandler select, bool compact, bool drawer = false)
    {
        var content = new Grid
        {
            Padding = new Thickness(8, compact ? 4 : 8),
            ColumnDefinitions = [new(compact ? 40 : 48), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = compact ? 8 : 12
        };
        content.Add(avatar);
        content.Add(details, 1);
        var badge = Badge(newCount);
        badge.Margin = 0;
        content.Add(badge, 2);
        content.InputTransparent = true;
        AutomationProperties.SetIsInAccessibleTree(content, false);
        var button = StartAlignedButton(new Button { BackgroundColor = Colors.Transparent });
        SemanticProperties.SetDescription(button, description);
        button.Clicked += select;
        var row = new Grid { MinimumHeightRequest = 48 };
        if (active)
        {
            VisualElement background = row;
            if (compact)
            {
                var highlight = new Border
                {
                    StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 },
                    InputTransparent = true
                };
                row.Add(highlight);
                background = highlight;
            }
            background.SetAppThemeColor(VisualElement.BackgroundColorProperty,
                drawer ? DrawerSelection : Selection, drawer ? DarkDrawerSelection : DarkSelection);
        }
        row.Add(content);
        row.Add(button);
        return Apply(row);
    }

    public static ImageButton Icon(string name, string description)
    {
        var button = new ImageButton
        {
            WidthRequest = 48, HeightRequest = 48, MinimumWidthRequest = 48, MinimumHeightRequest = 48,
            Padding = 12, CornerRadius = 24, BackgroundColor = Colors.Transparent, Aspect = Aspect.AspectFit
        };
        SetIcon(button, name);
        SemanticProperties.SetDescription(button, description);
        return button;
    }

    public static void SetIcon(ImageButton button, string name) =>
        button.SetAppTheme<ImageSource>(ImageButton.SourceProperty, ImageSource.FromFile($"{name}.png"), ImageSource.FromFile($"{name}_dark.png"));

    public static void SetIcon(Image image, string name) =>
        image.SetAppTheme<ImageSource>(Image.SourceProperty, ImageSource.FromFile($"{name}.png"), ImageSource.FromFile($"{name}_dark.png"));

    public static Label Metadata(Label label, string? sizeResource = null)
    {
        if (sizeResource is not null) label.SetDynamicResource(Label.FontSizeProperty, sizeResource);
        else if (!label.IsSet(Label.FontSizeProperty)) label.FontSize = 13;
        label.SetAppThemeColor(Label.TextColorProperty, Secondary, DarkSecondary);
        return label;
    }

    public static Grid ArrangementOptions(IReadOnlyList<string> sorts, int sortIndex, Action<int> sortChanged,
        IReadOnlyList<string> groups, int groupIndex, Action<int> groupChanged)
    {
        static VerticalStackLayout Choice(string heading, IReadOnlyList<string> options, int selected, Action<int> changed)
        {
            var picker = new Picker
            {
                Title = heading, ItemsSource = options.ToArray(), SelectedIndex = selected, FontSize = 14
            };
            SemanticProperties.SetDescription(picker, heading);
            picker.HandlerChanged += (_, _) =>
            {
                if (picker.Handler?.PlatformView is global::Android.Widget.EditText native) native.Background = null;
            };
            picker.SelectedIndexChanged += (_, _) =>
            {
                if (picker.SelectedIndex >= 0) changed(picker.SelectedIndex);
            };
            var chevron = new Image { WidthRequest = 18, HeightRequest = 18, InputTransparent = true, VerticalOptions = LayoutOptions.Center };
            SetIcon(chevron, "chevron_down");
            var content = new Grid { ColumnDefinitions = [new(GridLength.Star), new(24)] };
            content.Add(picker);
            content.Add(chevron, 1);
            var panel = Panel(content, new Thickness(8, 0));
            var open = new TapGestureRecognizer();
            open.Tapped += (_, _) => picker.Focus();
            panel.GestureRecognizers.Add(open);
            return new VerticalStackLayout
            {
                Spacing = 2,
                Children = { Metadata(new Label { Text = heading, FontSize = 12 }), panel }
            };
        }
        var sort = Choice(AppStrings.ReaderSortHeading, sorts, sortIndex, sortChanged);
        var group = Choice(AppStrings.ReaderGroupHeading, groups, groupIndex, groupChanged);
        var grid = new Grid
        {
            ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)],
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)], ColumnSpacing = 8, RowSpacing = 4
        };
        grid.Add(sort);
        grid.Add(group, 1);
        grid.SizeChanged += (_, _) =>
        {
            var fontScale = Platform.AppContext.Resources?.Configuration?.FontScale ?? 1;
            var wide = grid.Width >= 300 * fontScale;
            grid.ColumnDefinitions[1].Width = wide ? GridLength.Star : new GridLength(0);
            Grid.SetColumn(group, wide ? 1 : 0);
            Grid.SetRow(group, wide ? 0 : 1);
        };
        return Apply(grid);
    }

    public static Button Primary(Button button)
    {
        button.SetAppThemeColor(Button.BackgroundColorProperty, Accent, DarkAccent);
        button.SetAppThemeColor(Button.TextColorProperty, Colors.White, Color.FromArgb("#202020"));
        button.BorderWidth = 0;
        return button;
    }

    public static Button Subtle(Button button)
    {
        button.BackgroundColor = Colors.Transparent;
        button.BorderWidth = 0;
        return button;
    }

    public static Button StartAlignedButton(Button button)
    {
        Subtle(button);
        button.HorizontalOptions = LayoutOptions.Fill;
        button.HandlerChanged += (_, _) =>
        {
            if (button.Handler?.PlatformView is global::Android.Widget.Button native)
                native.Gravity = global::Android.Views.GravityFlags.Start | global::Android.Views.GravityFlags.CenterVertical;
        };
        return button;
    }

    /// <summary>A tinted drawer section with a thick colored rail and an uppercase heading, without extra spacing.</summary>
    public static Grid DrawerSection(string heading, DrawerSectionColors colors, params View[] items)
    {
        var title = new Label
        {
            Text = heading, FontSize = 12, FontAttributes = FontAttributes.Bold, CharacterSpacing = 1,
            TextTransform = TextTransform.Uppercase, Margin = new Thickness(8, 0, 8, 2)
        };
        title.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb(colors.Heading), Color.FromArgb(colors.DarkHeading));
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level2);
        SemanticProperties.SetDescription(title, heading);
        var content = new VerticalStackLayout { Padding = new Thickness(6, 8, 6, 4), Spacing = 0, Children = { title } };
        foreach (var item in items) content.Add(item);
        var rail = new ContentView { InputTransparent = true };
        rail.SetAppThemeColor(VisualElement.BackgroundColorProperty, Color.FromArgb(colors.Rail), Color.FromArgb(colors.DarkRail));
        AutomationProperties.SetIsInAccessibleTree(rail, false);
        var section = new Grid { ColumnDefinitions = [new(6), new(GridLength.Star)] };
        section.SetAppThemeColor(VisualElement.BackgroundColorProperty, Color.FromArgb(colors.Tint), Color.FromArgb(colors.DarkTint));
        section.Add(rail);
        section.Add(content, 1);
        return section;
    }

    /// <summary>A 48-dp drawer destination whose icon lines up with the child avatars.</summary>
    public static Button DrawerItem(string text, string icon)
    {
        var button = StartAlignedButton(new Button
        {
            Text = text, MinimumHeightRequest = 48, CornerRadius = 6, Padding = new Thickness(16, 0, 12, 0),
            ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 16)
        });
        button.SetAppTheme<ImageSource>(Button.ImageSourceProperty,
            ImageSource.FromFile($"{icon}.png"), ImageSource.FromFile($"{icon}_dark.png"));
        SetDrawerItemSelected(button, false);
        return button;
    }

    public static void SetDrawerItemSelected(Button button, bool selected)
    {
        button.FontAttributes = selected ? FontAttributes.Bold : FontAttributes.None;
        button.SetAppThemeColor(Button.BackgroundColorProperty,
            selected ? DrawerSelection : Colors.Transparent, selected ? DarkDrawerSelection : Colors.Transparent);
        button.SetAppThemeColor(Button.TextColorProperty,
            selected ? DrawerAccent : Foreground, selected ? DarkDrawerAccent : DarkForeground);
    }

    public static Border Panel(View content, Thickness padding)
    {
        var border = new Border
        {
            Content = content,
            Padding = padding,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 6 }
        };
        border.SetAppThemeColor(VisualElement.BackgroundColorProperty, Surface, DarkSurface);
        border.SetAppTheme<Brush>(Border.StrokeProperty, new SolidColorBrush(Stroke), new SolidColorBrush(DarkStroke));
        return border;
    }

    public static T Apply<T>(T element) where T : VisualElement
    {
        switch (element)
        {
            case ContentPage page:
                page.SetAppThemeColor(VisualElement.BackgroundColorProperty, Color.FromArgb("#F3F3F3"), Color.FromArgb("#202020"));
                break;
            case Label label when !label.IsSet(Label.TextColorProperty):
                label.SetAppThemeColor(Label.TextColorProperty, Foreground, DarkForeground);
                break;
            case Entry entry:
                entry.SetAppThemeColor(Entry.TextColorProperty, Foreground, DarkForeground);
                entry.SetAppThemeColor(Entry.PlaceholderColorProperty, Secondary, DarkSecondary);
                break;
            case Picker picker:
                picker.SetAppThemeColor(Picker.TextColorProperty, Foreground, DarkForeground);
                picker.SetAppThemeColor(Picker.TitleColorProperty, Secondary, DarkSecondary);
                break;
            case SearchBar search:
                search.SetAppThemeColor(SearchBar.TextColorProperty, Foreground, DarkForeground);
                search.SetAppThemeColor(SearchBar.PlaceholderColorProperty, Secondary, DarkSecondary);
                break;
            case Button button:
                if (!button.IsSet(VisualElement.BackgroundColorProperty))
                    button.SetAppThemeColor(VisualElement.BackgroundColorProperty, Surface, DarkSurface);
                if (!button.IsSet(Button.TextColorProperty))
                    button.SetAppThemeColor(Button.TextColorProperty, Accent, DarkAccent);
                if (!button.IsSet(Button.BorderColorProperty))
                    button.SetAppThemeColor(Button.BorderColorProperty, Stroke, DarkStroke);
                break;
            case BoxView line:
                line.SetAppThemeColor(BoxView.ColorProperty, Stroke, DarkStroke);
                break;
        }
        foreach (var child in ((IVisualTreeElement)element).GetVisualChildren().OfType<VisualElement>())
            Apply(child);
        return element;
    }
}
