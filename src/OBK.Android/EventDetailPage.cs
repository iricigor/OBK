using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

/// <summary>Every date and school-provided detail of one event; empty details are omitted.</summary>
internal sealed class EventDetailPage : ContentPage
{
    private readonly EventAgendaRow row;

    internal EventDetailPage(EventAgendaRow row)
    {
        this.row = row;
        Title = row.Title;
        LanguageToolbar.Add(this);
        var header = new VerticalStackLayout
        {
            Padding = 20, Spacing = 8,
            Children = { new Label { Text = row.Title, FontSize = 22, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap } }
        };
        if (row.HasOwners) header.Add(EventsPage.Owners(row.Owners));
        header.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.MessageHeaderSurface, ReaderTheme.DarkMessageHeaderSurface);
        var body = new VerticalStackLayout { Padding = new Thickness(20, 12, 20, 24), Spacing = 4 };
        body.Add(Heading(SharedStrings.EventsDates));
        if (row.Undated) body.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.EventsUndated }));
        foreach (var date in row.Dates)
        {
            var line = new Label
            {
                Text = date.Text, FontSize = 15, LineBreakMode = LineBreakMode.WordWrap,
                FontAttributes = date.Selected ? FontAttributes.Bold : FontAttributes.None
            };
            if (date.Selected) line.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
            body.Add(line);
        }
        if (row.HasDescription)
        {
            body.Add(Heading(SharedStrings.EventsDescription));
            body.Add(new Label { Text = row.Event.Description, FontSize = 15, LineBreakMode = LineBreakMode.WordWrap });
        }
        foreach (var field in row.Fields)
        {
            var label = ReaderTheme.Metadata(new Label { Text = field.Label, FontSize = 12, Margin = new Thickness(0, 10, 0, 0) });
            body.Add(label);
            body.Add(new Label { Text = field.Value, FontSize = 15, LineBreakMode = LineBreakMode.WordWrap });
        }
        Content = new ScrollView { Content = new VerticalStackLayout { Spacing = 0, Children = { header, body } } };
        ReaderTheme.Apply(this);
    }

    internal EventDetailPage Rebuild() => new(row);

    private static Label Heading(string text)
    {
        var heading = new Label { Text = text, FontSize = 13, FontAttributes = FontAttributes.Bold, Margin = new Thickness(0, 12, 0, 2) };
        heading.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
        return heading;
    }
}
