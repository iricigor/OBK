using Microsoft.Maui.Controls.Shapes;
using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal sealed class MessagePage : ContentPage
{
    private readonly ReaderSession session;
    private readonly Login account;
    private readonly MessageRef item;
    private readonly Archive? archive;
    private readonly Func<Login, MessageRef, Task> openRelated;
    private readonly VerticalStackLayout content = new() { Padding = 20, Spacing = 16 };
    private readonly Border header = ReaderTheme.Panel(new ContentView(), 16);
    private readonly Label status = new() { IsVisible = false };
    private readonly List<Button> actions = [];
    private readonly List<FileCard> fileCards = [];
    private readonly Grid translationBand = new()
    {
        ColumnDefinitions = [new(GridLength.Star), new(new GridLength(4, GridUnitType.Star)), new(GridLength.Star)]
    };
    private int availabilityVersion;
    private bool refreshingFiles;
    private bool refreshFilesAgain;
    private readonly Message message;
    private bool? compactHeader;
    private bool loaded;
    private bool busy;
    private bool loading;
    private CancellationTokenSource previewCancellation = new();
    private readonly ScrollView readingScroll = new();
    private sealed record FileCard(Attachment Attachment, Label Availability, Button Open, Button Share, Grid Actions)
    {
        public AttachmentInfo? Info { get; set; }
        public Image? Preview { get; init; }
        public Label? PreviewStatus { get; init; }
        public bool PreviewAttempted { get; set; }
        public InlinePdfPreview? Pdf { get; init; }
    }
    internal bool Busy => busy || loading;
    internal MessagePage Rebuild(Func<Login, MessageRef, Task> open) => new(session, account, item, archive, open);

    /// <param name="item">The message and its server folder key (received, sent or noticeboard).</param>
    /// <param name="archive">The owning account's archive, searched for possibly related messages.</param>
    /// <param name="openRelated">Opens a related message with the owning account on top of this page.</param>
    public MessagePage(ReaderSession session, Login account, MessageRef item, Archive? archive, Func<Login, MessageRef, Task> openRelated)
    {
        this.session = session;
        this.account = account;
        this.item = item;
        this.archive = archive;
        this.openRelated = openRelated;
        message = item.Message;
        Title = AppStrings.MessagePageTitle;
        LanguageToolbar.Add(this);
        header.StrokeThickness = 0;
        header.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.MessageHeaderSurface, ReaderTheme.DarkMessageHeaderSurface);
        UpdateHeader();
        var translate = new Button
        {
            Text = SharedStrings.TranslationAction, MinimumHeightRequest = 48,
            LineBreakMode = LineBreakMode.WordWrap, HorizontalOptions = LayoutOptions.Fill, BorderWidth = 1,
            BackgroundColor = Colors.Transparent,
            ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Right, 8)
        };
        translate.SetAppThemeColor(Button.BorderColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        translate.SetAppTheme<ImageSource>(Button.ImageSourceProperty,
            ImageSource.FromFile("external.png"), ImageSource.FromFile("external_dark.png"));
        SemanticProperties.SetHint(translate, SharedStrings.TranslationOpen);
        translate.Clicked += async (_, _) => await PerformAsync(TranslateAsync);
        translationBand.Add(translate, 1);
        actions.Add(translate);
        content.Add(header);
        content.Add(status);
        var layout = new Grid { RowDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
        readingScroll.Content = content;
        readingScroll.Scrolled += (_, _) => RefreshPdfViewports();
        readingScroll.SizeChanged += (_, _) => RefreshPdfViewports();
        content.SizeChanged += (_, _) => RefreshPdfViewports();
        layout.Add(readingScroll);
        layout.Add(new DownloadStatusView(this) { Session = session }, 0, 1);
        Content = layout;
        ReaderTheme.Apply(this);
        this.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.Surface, ReaderTheme.DarkSurface);
    }

    /// <summary>
    /// Lays the header out for the list density: Relaxed stacks subject, sender and date; Compact puts the sender and
    /// the date on one row with less padding.
    /// </summary>
    private void UpdateHeader()
    {
        var compact = ReaderPreferences.CompactDensity;
        if (compactHeader == compact) return;
        compactHeader = compact;
        var subject = new Label { Text = message.Title, FontAttributes = FontAttributes.Bold };
        subject.SetDynamicResource(Label.FontSizeProperty, "ReaderSubjectSize");
        var sender = new Label { Text = message.SenderName };
        sender.SetDynamicResource(Label.FontSizeProperty, "ReaderSenderSize");
        var date = new Label { Text = message.Date.ToString(SharedStrings.DateLongFormat, LanguageSettings.Culture) };
        date.SetDynamicResource(Label.FontSizeProperty, "ReaderMetaSize");
        sender.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.MessageHeaderSecondary, ReaderTheme.DarkMessageHeaderSecondary);
        date.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.MessageHeaderSecondary, ReaderTheme.DarkMessageHeaderSecondary);
        header.Padding = compact ? 12 : 16;
        if (compact)
        {
            sender.MaxLines = date.MaxLines = 1;
            sender.LineBreakMode = LineBreakMode.TailTruncation;
            sender.VerticalOptions = date.VerticalOptions = LayoutOptions.Center;
            date.HorizontalOptions = LayoutOptions.End;
            var rows = new Grid
            {
                ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)],
                RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)], ColumnSpacing = 12, RowSpacing = 2
            };
            rows.Add(subject);
            Grid.SetColumnSpan(subject, 2);
            rows.Add(sender, 0, 1);
            rows.Add(date, 1, 1);
            header.Content = rows;
        }
        else header.Content = new VerticalStackLayout { Spacing = 4, Children = { subject, sender, date } };
        ReaderTheme.Apply(header);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (previewCancellation.IsCancellationRequested)
        {
            previewCancellation.Dispose();
            previewCancellation = new();
        }
        // Settings can be opened on top of this page and change the density.
        UpdateHeader();
        translationBand.IsVisible = MessageTranslation.IsAvailable(ReaderPreferences.MessageTranslationEnabled, LanguageSettings.Code);
        session.DownloadChanged -= DownloadChanged;
        session.DownloadChanged += DownloadChanged;
        if (loaded)
        {
            await RefreshFileCardsSafelyAsync();
            return;
        }
        loaded = true;
        loading = true;
        try
        {
            var (parts, related) = await Task.Run(() => (MessageRenderer.Render(message.Text), FindRelated()));
            if (related.Count > 0) content.Add(RelatedBand(related));
            content.Add(translationBand);
            var text = new FormattedString();
            foreach (var part in parts)
            {
                var span = new Span
                {
                    Text = part.Text,
                    FontAttributes = (part.Bold || part.Heading ? FontAttributes.Bold : FontAttributes.None) |
                        (part.Italic ? FontAttributes.Italic : FontAttributes.None),
                    TextDecorations = part.Underline ? TextDecorations.Underline : TextDecorations.None
                };
                text.Spans.Add(span);
            }
            var body = new Label { FormattedText = text };
            body.SetDynamicResource(Label.FontSizeProperty, "ReaderBodySize");
            content.Add(body);
            var links = parts.Where(part => part.Link is not null).Select(part => part.Link!).Distinct().ToList();
            if (links.Count > 0) content.Add(new Label { Text = AppStrings.MessageLinksHeader, FontAttributes = FontAttributes.Bold });
            foreach (var link in links)
            {
                var button = ReaderTheme.Subtle(new Button { Text = link, LineBreakMode = LineBreakMode.WordWrap, HorizontalOptions = LayoutOptions.Fill });
                button.Clicked += async (_, _) => await PerformAsync(async () =>
                {
                    if (!await Launcher.TryOpenAsync(link))
                        throw new ObkException(AppStrings.ErrorNoAppForLink);
                });
                actions.Add(button);
                content.Add(button);
            }
            var attachments = new VerticalStackLayout { Spacing = 12 };
            if (message.Attachments.Count > 0)
            {
                attachments.Add(new Label { Text = AppStrings.MessageAttachmentsHeader, FontAttributes = FontAttributes.Bold });
                var band = ReaderTheme.Panel(attachments, 16);
                band.StrokeThickness = 0;
                band.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.AttachmentSurface, ReaderTheme.DarkAttachmentSurface);
                content.Add(band);
            }
            foreach (var attachment in message.Attachments)
            {
                var fileContent = new VerticalStackLayout { Spacing = 8 };
                fileContent.Add(new Label { Text = attachment.SafeName, FontSize = 14, FontAttributes = FontAttributes.Bold });
                attachments.Add(ReaderTheme.Panel(fileContent, 12));
                var availability = ReaderTheme.Metadata(new Label { Text = SharedStrings.DownloadAttachmentPending });
                fileContent.Add(availability);
                var open = new Button { Text = AppStrings.MessageOpenAttachment, IsVisible = FileNames.CanOpen(attachment.SafeName), LineBreakMode = LineBreakMode.WordWrap };
                var share = ReaderTheme.Subtle(new Button { Text = AppStrings.MessageShareAttachment, LineBreakMode = LineBreakMode.WordWrap });
                var fileActions = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 8, IsVisible = false };
                Image? preview = null;
                Label? previewStatus = null;
                if (AttachmentPreview.Supports(attachment.SafeName))
                {
                    preview = new Image { Aspect = Aspect.AspectFit, HeightRequest = 320, IsVisible = false };
                    SemanticProperties.SetDescription(preview, attachment.SafeName);
                    previewStatus = ReaderTheme.Metadata(new Label { Text = SharedStrings.AttachmentPreviewLoading });
                    fileContent.Add(preview);
                    fileContent.Add(previewStatus);
                }
                var card = new FileCard(attachment, availability, open, share, fileActions)
                {
                    Preview = preview, PreviewStatus = previewStatus,
                    Pdf = PdfPreview.Supports(attachment.SafeName) ? new InlinePdfPreview(session.Store, account, attachment,
                        message.Attachments.Count(file => PdfPreview.Supports(file.SafeName)), readingScroll) : null
                };
                if (card.Pdf is { } pdf)
                {
                    pdf.SizeChanged += (_, _) => pdf.Refresh();
                    fileContent.Add(pdf);
                }
                fileCards.Add(card);
                open.Clicked += async (_, _) => await PerformAsync(async () =>
                {
                    var info = card.Info ?? throw new ObkException(SharedStrings.ErrorAttachmentNotDownloaded);
                    var path = await session.ExportAsync(account, attachment);
                    AndroidAttachmentLauncher.Open(path, AttachmentMime.Resolve(attachment.SafeName, info.ContentType));
                });
                share.Clicked += async (_, _) => await PerformAsync(async () =>
                {
                    var info = card.Info ?? throw new ObkException(SharedStrings.ErrorAttachmentNotDownloaded);
                    var path = await session.ExportAsync(account, attachment);
                    var file = new ShareFile(path, AttachmentMime.Resolve(attachment.SafeName, info.ContentType));
                    await Share.RequestAsync(new ShareFileRequest(AppStrings.MessageShareAttachmentChooserTitle, file));
                });
                fileActions.Add(open, 0);
                fileActions.Add(share, 1);
                fileContent.Add(fileActions);
            }
            await RefreshFileCardsAsync();
            content.Add(ReaderTheme.Metadata(new Label { Text = AppStrings.MessageOfflineNotice }));
            if (message.Attachments.Count > 0)
                content.Add(ReaderTheme.Metadata(new Label { Text = AppStrings.MessageDecryptedCopyNotice }));
            ReaderTheme.Apply(content);
        }
        catch (Exception error) when (error is ObkException or IOException or UnauthorizedAccessException)
        {
            status.Text = error.Message;
            status.IsVisible = true;
            await DisplayAlertAsync(AppStrings.MessageReadFailedAlertTitle, error.Message, AppStrings.AlertOkButton);
        }
        finally { loading = false; }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        session.DownloadChanged -= DownloadChanged;
        availabilityVersion++;
        previewCancellation.Cancel();
        foreach (var card in fileCards)
        {
            card.Pdf?.Stop();
            if (card.Preview is not { } preview) continue;
            preview.Source = null;
            preview.IsVisible = false;
            card.PreviewAttempted = false;
        }
    }

    private void DownloadChanged() => MainThread.BeginInvokeOnMainThread(async () =>
    {
        if (loaded && session.Download is { } download && download.Account.Url == account.Url &&
            download.Account.Username == account.Username)
            await RefreshFileCardsSafelyAsync();
    });

    private async Task RefreshFileCardsSafelyAsync()
    {
        // Progress events arrive faster than metadata reads; coalesce them into at most one more pass.
        if (refreshingFiles) { refreshFilesAgain = true; return; }
        refreshingFiles = true;
        try
        {
            do
            {
                refreshFilesAgain = false;
                try { await RefreshFileCardsAsync(); }
                catch (Exception error) when (error is ObkException or IOException or UnauthorizedAccessException)
                {
                    status.Text = error.Message;
                    status.IsVisible = true;
                }
            } while (refreshFilesAgain);
        }
        finally { refreshingFiles = false; }
    }

    private async Task RefreshFileCardsAsync()
    {
        var version = ++availabilityVersion;
        var cards = fileCards.ToArray();
        var info = await Task.Run(() => cards.Select(card =>
            session.Store.AttachmentInfo(account.Url, account.Username, card.Attachment.Identifier)).ToArray());
        if (version != availabilityVersion) return;
        var pending = session.Download is { } download && download.Account.Url == account.Url &&
            download.Account.Username == account.Username && download.State is { MessagesReady: true, Running: true };
        for (var index = 0; index < cards.Length; index++)
        {
            var card = cards[index];
            card.Info = info[index];
            card.Pdf?.Configure(card.Info is not null, ReaderPreferences.PdfDisplayMode);
            card.Actions.IsVisible = card.Info is not null;
            card.Availability.IsVisible = card.Info is null;
            card.Availability.Text = pending ? SharedStrings.DownloadAttachmentPending : AppStrings.MessageAttachmentNotDownloaded;
            card.Open.IsEnabled = card.Share.IsEnabled = card.Info is not null && !busy;
            if (card.Info is not null && !actions.Contains(card.Open))
            {
                actions.Add(card.Open);
                actions.Add(card.Share);
            }
        }
        await RefreshPreviewsAsync(previewCancellation.Token);
    }

    private void RefreshPdfViewports()
    {
        foreach (var card in fileCards) card.Pdf?.Refresh();
    }

    private async Task RefreshPreviewsAsync(CancellationToken cancellation)
    {
        var images = fileCards.Where(card => card.Preview is not null).ToArray();
        var edge = AttachmentPreview.EdgeFor(images.Length);
        foreach (var card in images)
        {
            if (cancellation.IsCancellationRequested) return;
            if (card.Info is null)
            {
                card.PreviewStatus!.IsVisible = false;
                continue;
            }
            if (card.PreviewAttempted) continue;
            card.PreviewAttempted = true;
            card.PreviewStatus!.Text = SharedStrings.AttachmentPreviewLoading;
            card.PreviewStatus.IsVisible = true;
            try
            {
                var bytes = await AttachmentPreviewDecoder.LoadAsync(session.Store, account, card.Attachment, edge, cancellation);
                if (cancellation.IsCancellationRequested) return;
                card.Preview!.Source = ImageSource.FromStream(() => new MemoryStream(bytes, writable: false));
                card.Preview.IsVisible = true;
                card.PreviewStatus.IsVisible = false;
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return; }
            catch (Exception error) when (error is ObkException or IOException or ArgumentException or
                Java.Lang.RuntimeException)
            {
                if (cancellation.IsCancellationRequested) return;
                card.PreviewStatus.Text = error is ObkException ? error.Message : SharedStrings.AttachmentPreviewFailed;
            }
        }
    }

    private IReadOnlyList<RelatedLink> FindRelated()
    {
        if (archive is null) return [];
        var all = archive.Folders.SelectMany(folder => folder.Value.Select(other => new MessageRef(other, folder.Key)));
        return RelatedLinks.Build(MessageInsights.FindRelated(item, all), message.Date, DateTime.Today);
    }

    private Border RelatedBand(IReadOnlyList<RelatedLink> links)
    {
        var title = new Label
        {
            Text = SharedStrings.RelatedTitle, FontSize = 13, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center
        };
        title.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.MessageHeaderSecondary, ReaderTheme.DarkMessageHeaderSecondary);
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level2);
        var help = ReaderTheme.Icon("info", SharedStrings.RelatedHelpName);
        help.Padding = 14;
        help.Margin = new Thickness(-8, 0, 0, 0);
        help.Clicked += async (_, _) => await PerformAsync(() =>
            DisplayAlertAsync(SharedStrings.RelatedTitle, SharedStrings.RelatedHelpTooltip, AppStrings.AlertOkButton));
        var subject = Subject(message.Title);
        var rows = new VerticalStackLayout { Spacing = 4 };
        foreach (var link in links) rows.Add(RelatedRow(link, subject));
        // The 48 dp help button spans the band's top padding and the gap below the title, so neither is added.
        var band = new Border
        {
            Content = new VerticalStackLayout { Children = { new HorizontalStackLayout { Children = { title, help } }, rows } },
            Padding = new Thickness(12, 0, 12, 8), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 }
        };
        band.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.RelatedSurface, ReaderTheme.DarkRelatedSurface);
        return band;
    }

    /// <summary>A subject compared without case, accents or reply and forward prefixes.</summary>
    private static string Subject(string? title) => MessageInsights.Fold(MessageInsights.StripPrefixes(title));

    /// <summary>A one-line link; a second line shows the related subject only when it differs from the open message's.</summary>
    private Grid RelatedRow(RelatedLink link, string subject)
    {
        var related = link.Item.Message;
        var from = link.FromYou ? SharedStrings.RelatedFromYou :
            string.Join(' ', related.SenderName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var label = Localized.Format(SharedStrings.RelatedLabel, link.When, from);
        var direction = new Span { Text = link.Direction, FontAttributes = FontAttributes.Bold };
        direction.SetAppThemeColor(Span.TextColorProperty, ReaderTheme.MessageHeaderSecondary, ReaderTheme.DarkMessageHeaderSecondary);
        var context = new Span { Text = label };
        context.SetAppThemeColor(Span.TextColorProperty, ReaderTheme.RelatedLink, ReaderTheme.DarkRelatedLink);
        var heading = new Label
        {
            FormattedText = new FormattedString { Spans = { direction, new Span { Text = " " }, context } },
            FontSize = 13, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center
        };
        var arrow = new Image { WidthRequest = 20, HeightRequest = 20, VerticalOptions = LayoutOptions.Center };
        ReaderTheme.SetIcon(arrow, link.IsNext ? "related_next" : "related_previous");
        var details = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)], ColumnSpacing = 10, InputTransparent = true };
        details.Add(arrow);
        if (Subject(related.Title) == subject) details.Add(heading, 1);
        else
        {
            var other = new Label { Text = related.Title, FontSize = 14, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation };
            details.Add(new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { heading, other } }, 1);
        }
        AutomationProperties.SetIsInAccessibleTree(details, false);
        var card = new Border
        {
            Content = details, Padding = new Thickness(10, 4), StrokeThickness = 1, MinimumHeightRequest = 48,
            StrokeShape = new RoundRectangle { CornerRadius = 6 }, InputTransparent = true
        };
        card.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.MessageHeaderSurface, ReaderTheme.DarkMessageHeaderSurface);
        card.SetAppTheme<Brush>(Border.StrokeProperty, new SolidColorBrush(ReaderTheme.RelatedStroke), new SolidColorBrush(ReaderTheme.DarkRelatedStroke));
        var open = new Button { BackgroundColor = Colors.Transparent, BorderWidth = 0, Padding = 0 };
        SemanticProperties.SetDescription(open, Localized.Format(AppStrings.MessageRelatedDescription,
            Localized.Format(SharedStrings.RelatedAccessibleName, link.Direction, label, link.FullDate), related.Title));
        open.Clicked += async (_, _) => await PerformAsync(() => openRelated(account, link.Item));
        actions.Add(open);
        return new Grid { MinimumHeightRequest = 48, Children = { card, open } };
    }

    private async Task PerformAsync(Func<Task> action)
    {
        if (busy) return;
        busy = true;
        actions.ForEach(button => button.IsEnabled = false);
        try { await action(); }
        catch (Exception error) when (error is ObkException or IOException or UnauthorizedAccessException or FeatureNotSupportedException)
        {
            status.Text = error.Message;
            status.IsVisible = true;
            await DisplayAlertAsync(AppStrings.MessageActionFailedAlertTitle, error.Message, AppStrings.AlertOkButton);
        }
        finally
        {
            busy = false;
            actions.ForEach(button => button.IsEnabled = true);
        }
    }

    private Task TranslateAsync()
    {
        if (!MessageTranslation.IsAvailable(ReaderPreferences.MessageTranslationEnabled, LanguageSettings.Code))
            return Task.CompletedTask;
        return MessageTranslation.OpenAsync(async () =>
        {
            var codes = MessageTranslation.TargetCodes.OrderBy(code => code == LanguageSettings.Code ? 0 : 1).ToArray();
            var names = codes.Select(code => System.Globalization.CultureInfo.GetCultureInfo(code).NativeName).ToArray();
            var selected = await DisplayActionSheetAsync(SharedStrings.TranslationTarget, AppStrings.ReaderAccountsSheetCancel, null, names);
            var index = Array.IndexOf(names, selected);
            if (index < 0) return null;
            var request = MessageTranslation.Prepare(MessageTranslation.PlainText(message), codes[index]);
            var description = SharedStrings.TranslationTarget + ": " + names[index] + "\n\n" + SharedStrings.TranslationConsentDescription;
            if (request.RequiresCopy) description += "\n\n" + SharedStrings.TranslationLongMessage;
            return await DisplayAlertAsync(SharedStrings.TranslationConsentTitle, description,
                request.RequiresCopy ? SharedStrings.TranslationCopyOpen : SharedStrings.TranslationOpen,
                AppStrings.ReaderAccountsSheetCancel) ? request : null;
        }, async text =>
        {
            try { await Clipboard.Default.SetTextAsync(text); }
            catch (Exception error) when (error is FeatureNotSupportedException or FeatureNotEnabledException or PermissionException)
            {
                throw new ObkException(SharedStrings.TranslationErrorClipboard);
            }
        }, async uri =>
        {
            try
            {
                if (!await Browser.Default.OpenAsync(uri, BrowserLaunchMode.External))
                    throw new ObkException(SharedStrings.TranslationErrorBrowser);
            }
            catch (FeatureNotSupportedException) { throw new ObkException(SharedStrings.TranslationErrorBrowser); }
        });
    }
}
