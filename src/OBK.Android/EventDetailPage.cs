using OBK.Core;
using OBK.Core.Localization;
using OBK.AndroidApp.Localization;
using Android.Content;
using Android.Provider;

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
        var title = new Grid { ColumnDefinitions = [new(GridLength.Star), new(32)] };
        title.Add(new Label
        {
            Text = row.Title, FontSize = 22, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap
        });
        if (row.Event.Type.Length > 0)
        {
            var typeIcon = new Image { WidthRequest = 24, HeightRequest = 24, VerticalOptions = LayoutOptions.Center };
            ReaderTheme.SetIcon(typeIcon, "events");
            SemanticProperties.SetDescription(typeIcon, row.Event.Type);
            title.Add(typeIcon, 1);
        }
        var header = new VerticalStackLayout
        {
            Padding = 20, Spacing = 8,
            Children = { title }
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
        if (row.Time is not null)
        {
            var calendar = new Button
            {
                Text = AppStrings.EventsAddToCalendar, HorizontalOptions = LayoutOptions.Start,
                Margin = new Thickness(0, 8, 0, 0)
            };
            calendar.Clicked += async (_, _) => await AddToCalendarAsync();
            body.Add(calendar);
        }
        if (row.HasDescription)
        {
            body.Add(Heading(SharedStrings.EventsDescription));
            body.Add(new Label { Text = row.Description, FontSize = 15, LineBreakMode = LineBreakMode.WordWrap });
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

    private async Task AddToCalendarAsync()
    {
        if (row.Time is not { } time) return;
        var end = time.WholeDay
            ? new DateTimeOffset(time.LastDate.AddDays(1).ToDateTime(TimeOnly.MinValue), time.End.Offset)
                .ToUnixTimeMilliseconds()
            : time.End.ToUnixTimeMilliseconds();
        using var intent = new Intent(Intent.ActionInsert);
        intent.SetData(CalendarContract.Events.ContentUri);
        intent.PutExtra(CalendarContract.ExtraEventBeginTime, time.Start.ToUnixTimeMilliseconds());
        intent.PutExtra(CalendarContract.ExtraEventEndTime, end);
        intent.PutExtra(CalendarContract.ExtraEventAllDay, time.WholeDay);
        intent.PutExtra(CalendarContract.Events.InterfaceConsts.Title, row.Title);
        intent.PutExtra(CalendarContract.Events.InterfaceConsts.Description, row.Description);
        intent.PutExtra(CalendarContract.Events.InterfaceConsts.EventLocation, string.Join(", ", row.Event.Rooms));
        try
        {
            Platform.CurrentActivity?.StartActivity(intent);
        }
        catch (ActivityNotFoundException)
        {
            await DisplayAlertAsync(AppStrings.ReaderOperationFailedAlertTitle, AppStrings.EventsCalendarUnavailable,
                AppStrings.AlertOkButton);
        }
    }

    private static Label Heading(string text)
    {
        var heading = new Label { Text = text, FontSize = 13, FontAttributes = FontAttributes.Bold, Margin = new Thickness(0, 12, 0, 2) };
        heading.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
        return heading;
    }
}
