using OBK.App;
using OBK.Core;
using OBK.Core.Localization;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;

namespace OBK.Tests;

[Collection("Language")]
public sealed class PresentationTests
{
    [Theory]
    [InlineData("true", "2026-11-22T14:03:04Z", true)]
    [InlineData("true", "2026-11-22T16:03:04.1234567+02:00", true)]
    [InlineData("false", "2026-11-22T14:03:04.1234567Z", false)]
    public void BuildIdentityUsesExplicitOriginAndNormalizesUtc(string origin, string timestamp, bool local)
    {
        var build = BuildIdentity.FromMetadata(origin, timestamp);
        Assert.Equal(local, build.IsLocal);
        Assert.Equal("2026-11-22 14:03 UTC", build.TimestampText);
        Assert.Equal(TimeSpan.Zero, build.BuiltAt.Offset);
        Assert.EndsWith("+00:00", build.FullTimestampText);
    }

    [Theory]
    [InlineData(null, "2026-11-22T14:03:04Z")]
    [InlineData("development", "2026-11-22T14:03:04Z")]
    [InlineData("true", null)]
    [InlineData("true", "yesterday")]
    [InlineData("false", "2026-11-22T14:03:04")]
    public void BuildIdentityRejectsMissingOrInvalidMetadata(string? origin, string? timestamp)
    {
        Assert.Throws<InvalidOperationException>(() => BuildIdentity.FromMetadata(origin, timestamp));
    }

    [Fact]
    public void PaletteAssignmentsAreStableAndFileKindsAreCaseInsensitive()
    {
        Assert.Equal(Palette.PairIndex("Jana Nováková"), Palette.PairIndex("  jana nováková "));
        Assert.Equal(1, Palette.PairIndex("Test School Office"));
        Assert.All(new[] { "", "a", "Marko", "Teacher" }, v => Assert.InRange(Palette.PairIndex(v), 0, Palette.PairCount - 1));
        Assert.Equal("BadgePdf", Palette.FileKey(".PDF"));
        Assert.Equal("BadgePptx", Palette.FileKey("pptx"));
        Assert.Equal("BadgeFile", Palette.FileKey(""));
        Assert.Equal("BadgeFile", Palette.FileKey("zip"));
    }

    [Fact]
    public void LargeInitialRequiresAllExplicitChildNamesToBeOneWord()
    {
        var anna = new Login("https://sample.example", "anna", ChildName: "Anna");
        var tomas = new Login("https://sample.example", "tomas", ChildName: "  Tomas  ");
        var school = new Login("https://other.example", "parent", SchoolName: "Example Primary School");
        Assert.True(AvatarPresentation.UseLargeInitial(anna, [anna, tomas, school]));
        Assert.False(AvatarPresentation.UseLargeInitial(school, [anna, tomas, school]));
        Assert.False(AvatarPresentation.UseLargeInitial(anna, [anna, tomas with { ChildName = "Tomas Novak" }]));
        Assert.False(AvatarPresentation.UseLargeInitial(anna with { ChildName = "Anna\tNovak" }, [anna]));
        Assert.False(AvatarPresentation.UseLargeInitial(null, []));
    }

    [Fact]
    public void AvatarInitialsUseWholeTextElementsAndWhitespaceSeparatedNames()
    {
        Assert.Equal("AN", AvatarPresentation.Initials(" Anna\tNovak "));
        Assert.Equal("A\u0301N", AvatarPresentation.Initials("a\u0301nna Novak"));
        Assert.Equal("A", AvatarPresentation.Initials("Anna"));
    }

    [Fact]
    public void AccountAvatarColorsDoNotDependOnNamesOrOrder()
    {
        var login = new Login("https://sample.example", "anna", ChildName: "Anna");
        var renamed = login with { ChildName = "Anna Novak" };
        var key = login.Url + "|" + login.Username;
        Assert.Equal(Palette.PairIndex(key), AvatarPresentation.PaletteIndex(key));
        Assert.Equal(AvatarPresentation.PaletteIndex(key),
            AvatarPresentation.PaletteIndex(renamed.Url + "|" + renamed.Username));
        Assert.Equal(AvatarPresentation.PaletteIndex(key),
            AvatarPresentation.PaletteIndex("  " + key.ToUpperInvariant() + "  "));
    }

    [Fact]
    public void RelatedRowsAreChronologicalNumberedOutwardAndShowTheSender()
    {
        Message Make(string id, int day, string sender) => new()
        {
            Id = id, Title = "Hodnocení", Text = "", Attachments = [],
            SentDate = new DateTimeOffset(2026, 9, day, 10, 0, 0, TimeSpan.FromHours(2)).ToString("O"),
            Sender = System.Text.Json.JsonSerializer.SerializeToElement(new { Name = sender })
        };
        var related = new RelatedMessages(
            [new(new(Make("p1", 20, "Jan Novák"), "received"), 1), new(new(Make("p2", 10, "Parent"), "sent"), 1)],
            [new(new(Make("n1", 25, "Jan Novák"), "received"), 1)]);
        var rows = RelatedRow.Build(null!, related, new DateTimeOffset(2026, 9, 21, 10, 0, 0, TimeSpan.FromHours(2)),
            new DateTime(2026, 9, 30));
        Assert.Equal(["p2", "p1", "n1"], rows.Select(r => r.Item.Message.Id));
        Assert.Equal(["Previous (2)", "Previous (1)", "Next"], rows.Select(r => r.Direction));
        Assert.Equal("you", rows[0].From);
        Assert.Equal("1 day before \u2022 From: Jan Novák", rows[1].Label);
        Assert.Equal("Hodnocení\n20 Sep 2026 10:00", rows[1].ToolTip);
        Assert.Equal("Previous (1): 1 day before \u2022 From: Jan Novák, 20 Sep 2026 10:00", rows[1].AccessibleName);
        Assert.Equal("4 days after \u2022 From: Jan Novák", rows[2].Label);
    }

    [Fact]
    public async Task ThemesAndAsyncSelectionsStayReactiveWithoutChangingArchiveReadState()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var originalCulture = CultureInfo.CurrentCulture;
            var originalUiCulture = CultureInfo.CurrentUICulture;
            var originalDefault = CultureInfo.DefaultThreadCurrentCulture;
            var originalDefaultUi = CultureInfo.DefaultThreadCurrentUICulture;
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            _ = application.Dispatcher.BeginInvoke(new Action(async () =>
            {
                var directory = Path.Combine(Path.GetTempPath(), "obk-presentation-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var store = await Task.Run(async () =>
                    {
                        var storage = new LocalStore(Path.Combine(directory, "test.sqlite3"));
                        var folders = Folders.Empty();
                        var attachments = Enumerable.Range(0, 6).Select(i => new Attachment { Id = $"file-{i}", Name = $"file-{i}.pdf" }).ToList();
                        folders["received"].Add(new Message
                        {
                            Id = "first", Title = "First", Text = "<p>First content</p><script>not rendered</script>",
                            SentDate = SchoolYear.Current().Start.ToString("O"), Read = false, Attachments = attachments
                        });
                        folders["received"].Add(new Message
                        {
                            Id = "second", Title = "Second", Text = "<p>Second content</p>",
                            SentDate = SchoolYear.Current().Start.AddDays(2).ToString("O"), Read = true, Attachments = []
                        });
                        folders["sent"].Add(new Message
                        {
                            Id = "sent-old", Title = "Older sent message", Text = "Older sent content",
                            SentDate = SchoolYear.Current().Start.ToString("O"), Read = true, Attachments = []
                        });
                        folders["sent"].Add(new Message
                        {
                            Id = "sent-new", Title = "Newest sent message", Text = "Newest sent content",
                            SentDate = SchoolYear.Current().Start.AddDays(3).ToString("O"), Read = true, Attachments = []
                        });
                        folders["sent"].Add(new Message
                        {
                            Id = "sent-excuse", Title = "omluvenka", Text = "Excuse", Read = true, Attachments = [],
                            SentDate = SchoolYear.Current().Start.AddDays(1).ToString("O"),
                            Extra = new() { ["Type"] = System.Text.Json.JsonSerializer.SerializeToElement("OMLUVENKA") }
                        });
                        storage.SaveArchive("https://school.example", "test", SchoolYear.Current(), "Test school", folders);
                        storage.SaveArchive("https://school.example", "other", SchoolYear.Current(), "Other account", folders);
                        foreach (var attachment in attachments)
                        {
                            using var input = new MemoryStream([1, 2, 3]);
                            await storage.SaveAttachmentAsync("https://school.example", "test", attachment, input, expectedSize: 3, contentType: "application/pdf");
                        }
                        return storage;
                    });
                    var theme = new ThemeManager(Path.Combine(directory, "appearance.json"));
                    string? exported = null;
                    var vm = new MainViewModel(store, theme, (_, _) => { },
                        (row, action) => { exported = row.Attachment.Identifier + ":" + action; return Task.CompletedTask; },
                        _ => Task.CompletedTask);
                    MessageRow M(string id) => vm.Messages.Single(m => m.Message.Id == id);
                    async Task WaitForFolderAsync()
                    {
                        await vm.FolderReady;
                        await vm.MessageReady;
                    }
                    await vm.InitializeAsync();
                    Assert.True(vm.ShowingAllChildren);
                    await vm.SelectAccountAsync(vm.Accounts.Single(a => a.Login.Username == "test"));
                    Assert.False(vm.ShowingAllChildren);
                    Assert.False(theme.AllChildren);
                    await vm.ActivateAccountAsync("https://school.example", "test");
                    await WaitForFolderAsync();
                    Assert.Equal(2, vm.Messages.Count);
                    Assert.Equal("second", vm.SelectedMessage?.Message.Id);
                    await vm.ActivateAccountAsync("https://school.example", "test",
                        childName: "Anežka", schoolName: "Selected school");
                    await WaitForFolderAsync();
                    Assert.Equal("Anežka", vm.AccountLabel);
                    Assert.Contains("Anežka", vm.WindowTitle);
                    await vm.ActivateAccountAsync("https://school.example", "test");
                    await WaitForFolderAsync();
                    Assert.Equal("Test school", vm.AccountLabel);
                    vm.SelectedMessage = M("first");
                    await vm.MessageReady;
                    Assert.Equal(3, vm.VisibleAttachments.Count);
                    Assert.Equal("+3 more", vm.MoreAttachmentsLabel);
                    Assert.True(vm.SaveAllCommand.CanExecute(null));
                    var firstFile = vm.VisibleAttachments[0];
                    vm.OpenAttachmentCommand.Execute(firstFile);
                    Assert.Equal("file-0:open", exported);
                    vm.IsExporting = true;
                    Assert.False(vm.SaveAttachmentCommand.CanExecute(firstFile));
                    vm.IsExporting = false;
                    vm.ExpandAttachmentsCommand.Execute(null);
                    Assert.Equal(6, vm.VisibleAttachments.Count);
                    Assert.False(M("first").Message.Read);
                    Assert.False(M("first").IsNew);

                    vm.SelectedFolder = vm.Navigation.Single(f => f.Key == "sent");
                    await WaitForFolderAsync();
                    Assert.Equal("sent-new", vm.SelectedMessage?.Message.Id);
                    vm.SelectedMessage = vm.Messages.Single(m => m.Message.Id == "sent-old");
                    vm.SelectedFolder = vm.Navigation.Single(f => f.Key == "received");
                    await WaitForFolderAsync();
                    Assert.Equal("first", vm.SelectedMessage?.Message.Id);
                    vm.SelectedFolder = vm.Navigation.Single(f => f.Key == "sent");
                    await WaitForFolderAsync();
                    Assert.Equal("sent-old", vm.SelectedMessage?.Message.Id);
                    Assert.DoesNotContain(vm.Messages, m => m.Message.Id == "sent-excuse");
                    vm.SelectedFolder = vm.Navigation.Single(f => f.Key == "excuses");
                    await WaitForFolderAsync();
                    Assert.Equal("sent-excuse", Assert.Single(vm.Messages).Message.Id);
                    Assert.Equal(["noticeboard", "received", "sent", "excuses", "marks", "absences", "events"], vm.Navigation.Select(f => f.Key));
                    vm.SelectedFolder = vm.Navigation.Single(f => f.Key == "noticeboard");
                    await WaitForFolderAsync();
                    Assert.Null(vm.SelectedMessage);
                    Assert.Empty(vm.Body);
                    vm.SelectedFolder = vm.Navigation.Single(f => f.Key == "received");
                    await WaitForFolderAsync();
                    Assert.Equal("first", vm.SelectedMessage?.Message.Id);
                    await vm.ActivateAccountAsync("https://school.example", "test");
                    await WaitForFolderAsync();
                    Assert.Equal("first", vm.SelectedMessage?.Message.Id);

                    vm.SelectedMessage = M("second");
                    vm.SelectedMessage = M("first");
                    vm.SelectedMessage = M("second");
                    await vm.MessageReady;
                    Assert.Equal("Second", vm.Subject);
                    Assert.Contains("Second content", string.Concat(vm.Body.Select(p => p.Text)));
                    Assert.False(vm.HasAttachments);
                    vm.SelectedFolder = vm.Navigation.Single(f => f.Key == "sent");
                    vm.SelectedFolder = vm.Navigation.Single(f => f.Key == "received");
                    await WaitForFolderAsync();
                    Assert.Equal("Inbox", vm.FolderTitle);
                    Assert.Equal(2, vm.Messages.Count);
                    Assert.Equal("noticeboard", vm.Navigation[0].Key);
                    Assert.Equal(["second", "first"], vm.Messages.Select(m => m.Message.Id));
                    Assert.Equal([false, true], vm.Messages.Select(m => m.IsAlternate));
                    vm.SearchText = "SECOND conténť";
                    await vm.FolderReady;
                    Assert.Equal("second", Assert.Single(vm.Messages).Message.Id);
                    Assert.False(Assert.Single(vm.Messages).IsAlternate);
                    Assert.Equal("1 of 2 messages match", vm.FolderCaption);
                    vm.SearchText = "";
                    await vm.FolderReady;
                    Assert.Equal(2, vm.Messages.Count);
                    Assert.Equal("second", vm.SelectedMessage?.Message.Id);
                    Assert.Contains("Second content", string.Concat(vm.Body.Select(p => p.Text)));

                    vm.SelectedMessage = M("first");
                    await vm.ActivateAccountAsync("https://school.example", "other");
                    await WaitForFolderAsync();
                    Assert.Equal("second", vm.SelectedMessage?.Message.Id);
                    vm.SelectedMessage = M("first");
                    await vm.ActivateAccountAsync("https://school.example", "other", new SchoolYear(SchoolYear.Current().StartYear + 1));
                    await WaitForFolderAsync();
                    Assert.Null(vm.SelectedMessage);
                    await vm.ActivateAccountAsync("https://school.example", "other", SchoolYear.Current());
                    await WaitForFolderAsync();
                    Assert.Equal("second", vm.SelectedMessage?.Message.Id);
                    await vm.ActivateAccountAsync("https://school.example", "test");
                    await WaitForFolderAsync();
                    vm.SelectedMessage = M("first");
                    await Task.Run(() =>
                    {
                        var archive = store.LoadArchive("https://school.example", "test", SchoolYear.Current()) ??
                            throw new InvalidOperationException("Test archive is missing.");
                        archive.Folders["received"].RemoveAll(m => m.Id == "first");
                        store.SaveArchive("https://school.example", "test", SchoolYear.Current(), "Test school", archive.Folders);
                    });
                    await vm.ActivateAccountAsync("https://school.example", "test");
                    await WaitForFolderAsync();
                    Assert.Equal("second", vm.SelectedMessage?.Message.Id);

                    await Task.Run(() => store.SaveAccount("https://school.example", "other"));
                    await vm.ActivateAccountAsync("https://school.example", "other");
                    var accountOrder = vm.Accounts.Select(a => a.Login.Username).ToArray();
                    await Task.Run(() => store.SaveAccount("https://school.example", "test"));
                    await vm.ActivateAccountAsync("https://school.example", "test");
                    await WaitForFolderAsync();
                    Assert.Equal(accountOrder, vm.Accounts.Select(a => a.Login.Username));
                    Assert.Equal("test", vm.Accounts.Single(a => a.IsCurrent).Login.Username);

                    var surface = new Border();
                    var text = new TextBlock();
                    surface.SetResourceReference(Border.BackgroundProperty, "Surface");
                    text.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
                    surface.Child = text;
                    var reader = new RichTextBox();
                    var panel = new StackPanel();
                    panel.Children.Add(surface);
                    panel.Children.Add(reader);
                    var window = new Window { Content = panel, Width = 240, Height = 160 };
                    window.Show();
                    MessageDocument.SetParts(reader, Enumerable.Repeat(new TextPart("stale", false, false, false, false), 200).ToArray());
                    MessageDocument.SetParts(reader, [new("current", false, false, false, false)]);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Assert.Equal("current\r\n", new TextRange(reader.Document.ContentStart, reader.Document.ContentEnd).Text);
                    Assert.Equal(Colors.White, ((SolidColorBrush)surface.Background).Color);
                    await theme.ToggleAsync();
                    Assert.Equal(Color.FromRgb(43, 43, 43), ((SolidColorBrush)surface.Background).Color);
                    Assert.Equal(Colors.White, ((SolidColorBrush)text.Foreground).Color);
                    theme.Apply("Light");
                    await theme.InitializeAsync();
                    Assert.True(theme.IsDark);
                    await theme.ToggleAsync();
                    Assert.Equal(Colors.White, ((SolidColorBrush)surface.Background).Color);
                    var settingsPath = Path.Combine(directory, "appearance.json");
                    Assert.True(theme.MessageTranslationEnabled);
                    Assert.False(theme.RoundSubjectAverages);
                    await theme.SetRoundSubjectAveragesAsync(true);
                    Assert.True(vm.Marks.RoundSubjectAverages);
                    await theme.SetMessageTranslationEnabledAsync(false);
                    Assert.False(theme.AlwaysRefreshAllChildren);
                    Assert.Equal(0, theme.RefreshIntervalMinutes);
                    await theme.SetRefreshIntervalAsync(240);
                    await theme.SetAlwaysRefreshAllChildrenAsync(true);
                    await theme.SetReadingSizeAsync("Large");
                    await theme.SetListDensityAsync("Compact");
                    await theme.SetMarksArrangementAsync(MarksSort.Title, MarksGrouping.Child);
                    Assert.Equal(16.0, (double)application.Resources["ReaderBodySize"]);
                    Assert.Equal(new Thickness(12, 4, 12, 4), (Thickness)application.Resources["ListRowPadding"]);
                    var restored = new ThemeManager(settingsPath);
                    var preferenceVm = new MainViewModel(store, restored, (_, _) => { },
                        (_, _) => Task.CompletedTask, _ => Task.CompletedTask);
                    Assert.False(preferenceVm.Marks.RoundSubjectAverages);
                    var refreshSetting = new CheckBox();
                    refreshSetting.SetBinding(CheckBox.IsCheckedProperty,
                        new System.Windows.Data.Binding(nameof(ThemeManager.AlwaysRefreshAllChildren))
                        {
                            Source = restored, Mode = System.Windows.Data.BindingMode.OneWay
                        });
                    await restored.InitializeAsync();
                    Assert.Equal(MarksSort.Title, restored.MarksSort);
                    Assert.True(restored.RoundSubjectAverages);
                    Assert.True(preferenceVm.Marks.RoundSubjectAverages);
                    Assert.Equal(MarksGrouping.Child, restored.MarksGrouping);
                    Assert.False(restored.MessageTranslationEnabled);
                    Assert.False(restored.TranslationAvailable);
                    await restored.SetMessageTranslationEnabledAsync(true);
                    LanguageSettings.Apply("cs");
                    Assert.True(restored.MessageTranslationEnabled);
                    Assert.False(restored.TranslationAvailable);
                    Assert.False(restored.TranslationSettingVisible);
                    LanguageSettings.Apply("en");
                    Assert.True(restored.TranslationAvailable);
                    Assert.True(restored.IsLargeText && restored.IsCompactList && restored.IsLight);
                    Assert.False(restored.AllChildren);
                    Assert.True(restored.AlwaysRefreshAllChildren);
                    Assert.Equal(240, restored.RefreshIntervalMinutes);
                    Assert.True(restored.GradeEstimation.Shared.Enabled);
                    Assert.False(restored.GradeEstimation.PerChild);
                    var gradeOwner = new Login("https://school.example", "grade-child");
                    await theme.SetGradeEstimationAsync(theme.GradeEstimation.WithPerChild(true, [gradeOwner])
                        .WithValue(gradeOwner, new(false, 0.25m)));
                    await restored.InitializeAsync();
                    Assert.Equal(new GradeEstimation(false, 0.25m), restored.GradeEstimation.Resolve(gradeOwner));
                    Assert.False(restored.MessageTranslationEnabled);
                    await restored.SetMessageTranslationEnabledAsync(true);
                    await theme.InitializeAsync();
                    Assert.Equal(new GradeEstimation(false, 0.25m), theme.GradeEstimation.Resolve(gradeOwner));
                    Assert.True(theme.MessageTranslationEnabled);
                    await theme.SetGradeEstimationAsync(theme.GradeEstimation.WithPerChild(false, []));
                    await restored.InitializeAsync();
                    Assert.True(restored.GradeEstimation.Resolve(gradeOwner).Enabled);
                    Assert.Equal(0.25m, restored.GradeEstimation.Child(gradeOwner).Offset);
                    await Task.WhenAll(theme.SetRefreshIntervalAsync(15), theme.SetRefreshIntervalAsync(60), theme.SetRefreshIntervalAsync(1440));
                    await restored.InitializeAsync();
                    Assert.Equal(1440, restored.RefreshIntervalMinutes);
                    Assert.True(refreshSetting.IsChecked);
                    await restored.SetAlwaysRefreshAllChildrenAsync(false);
                    await theme.InitializeAsync();
                    Assert.False(theme.AlwaysRefreshAllChildren);
                    await File.WriteAllTextAsync(settingsPath, "{\"Theme\":\"Light\",\"ReadingSize\":\"huge\",\"ListDensity\":\"tiny\"}");
                    await restored.InitializeAsync();
                    Assert.Equal(MarksSort.Date, restored.MarksSort);
                    Assert.False(restored.RoundSubjectAverages);
                    Assert.False(preferenceVm.Marks.RoundSubjectAverages);
                    Assert.Equal(MarksGrouping.None, restored.MarksGrouping);
                    await File.WriteAllTextAsync(settingsPath, "{\"Theme\":\"Light\",\"MarksSort\":999}");
                    await Assert.ThrowsAsync<ObkException>(() => restored.InitializeAsync());
                    await File.WriteAllTextAsync(settingsPath, "{\"Theme\":\"Light\",\"ReadingSize\":\"huge\",\"ListDensity\":\"tiny\"}");
                    await restored.InitializeAsync();
                    Assert.True(restored.IsMediumText && restored.IsRelaxedList);
                    Assert.True(restored.MessageTranslationEnabled);
                    Assert.Null(restored.AllChildren);
                    Assert.False(restored.AlwaysRefreshAllChildren);
                    Assert.Equal(0, restored.RefreshIntervalMinutes);
                    Assert.Equal(0.50m, restored.GradeEstimation.Shared.Offset);
                    Assert.False(restored.GradeEstimation.PerChild);
                    Assert.False(refreshSetting.IsChecked);
                    Assert.Equal(14.0, (double)application.Resources["ReaderBodySize"]);
                    await Assert.ThrowsAsync<ObkException>(() => restored.SetReadingSizeAsync("huge"));
                    await Assert.ThrowsAsync<ObkException>(() => restored.SetRefreshIntervalAsync(5));
                    await File.WriteAllTextAsync(settingsPath, "{\"Theme\":\"Light\",\"RefreshIntervalMinutes\":5}");
                    await Assert.ThrowsAsync<ObkException>(() => restored.InitializeAsync());
                    await File.WriteAllTextAsync(settingsPath, "{\"Theme\":\"invalid\"}");
                    await Assert.ThrowsAsync<ObkException>(() => theme.InitializeAsync());
                    window.Close();

                    application.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("/OBK;component/Themes/Controls.xaml", UriKind.Relative)
                    });
                    application.Resources["VisibleIf"] = new BooleanVisibilityConverter();
                    application.Resources["AnyTrue"] = new AnyTrueConverter();
                    application.Resources["ThemeBrush"] = new ThemeBrushConverter();
                    await AttachmentPreviewTests.VerifyWindowAsync(directory);
                    await PdfPreviewTests.VerifyWindowAsync(directory);
                    var wrapReader = new RichTextBox
                    {
                        IsReadOnly = true, IsDocumentEnabled = true, BorderThickness = new Thickness(0),
                        Padding = new Thickness(0), VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
                    };
                    var wrapWindow = new Window { Width = 450, Height = 280, Content = wrapReader };
                    try
                    {
                        var longBody = string.Join(" ", Enumerable.Repeat("Fictional school trip arrangements.", 12));
                        MessageDocument.SetParts(wrapReader, [new(longBody, false, false, false, false)]);
                        MessageDocument.SetTranslationCommand(wrapReader, new RelayCommand(_ => { }));
                        MessageDocument.SetShowTranslation(wrapReader, true);
                        wrapWindow.Show();
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        wrapWindow.UpdateLayout();
                        var paragraph = Assert.IsType<Paragraph>(wrapReader.Document.Blocks.FirstBlock);
                        var floater = Assert.IsType<Floater>(paragraph.Inlines.FirstInline);
                        var action = Assert.IsType<Button>(Assert.IsType<BlockUIContainer>(floater.Blocks.FirstBlock).Child);
                        Assert.Equal(HorizontalAlignment.Right, floater.HorizontalAlignment);
                        Assert.Equal(SharedStrings.TranslationAction, AutomationProperties.GetName(action));
                        Assert.True(action.Focus());
                        var buttonPosition = action.TranslatePoint(new Point(0, 0), wrapReader);
                        var run = Assert.IsType<Run>(paragraph.Inlines.LastInline);
                        var rectangles = Enumerable.Range(0, longBody.Length)
                            .Select(index => run.ContentStart.GetPositionAtOffset(index)!.GetCharacterRect(LogicalDirection.Forward))
                            .Where(rect => !rect.IsEmpty).ToArray();
                        var beside = rectangles.Where(rect => rect.Top < buttonPosition.Y + action.ActualHeight).ToArray();
                        var below = rectangles.Where(rect => rect.Top >= buttonPosition.Y + action.ActualHeight + 10).ToArray();
                        Assert.NotEmpty(beside);
                        Assert.NotEmpty(below);
                        Assert.All(beside, rect => Assert.True(rect.Right <= buttonPosition.X, "Text must not overlap the floated action."));
                        Assert.Contains(below, rect => rect.Right > buttonPosition.X + 20);
                        var consent = new TranslationWindow(wrapWindow, "Dobrý den");
                        Assert.NotNull(consent.Request);
                        Assert.Contains("tl=en", consent.Request.Destination.Query);
                        Assert.False(((Button)consent.FindName("OpenButton")).IsDefault);
                        Assert.Equal(Visibility.Collapsed, ((TextBlock)consent.FindName("LongMessageNotice")).Visibility);
                        var target = (ComboBox)consent.FindName("TargetLanguage");
                        target.SelectedValue = "uk";
                        Assert.Contains("tl=uk", consent.Request.Destination.Query);
                        var longConsent = new TranslationWindow(wrapWindow, new string('ě', 400));
                        Assert.True(longConsent.Request!.RequiresCopy);
                        Assert.Equal(Visibility.Visible, ((TextBlock)longConsent.FindName("LongMessageNotice")).Visibility);
                        Assert.Equal(SharedStrings.TranslationCopyOpen, ((TextBlock)longConsent.FindName("OpenLabel")).Text);
                        MessageDocument.SetShowTranslation(wrapReader, false);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Assert.IsType<Run>(Assert.IsType<Paragraph>(wrapReader.Document.Blocks.FirstBlock).Inlines.FirstInline);
                        Assert.Contains(longBody, new TextRange(wrapReader.Document.ContentStart, wrapReader.Document.ContentEnd).Text);
                    }
                    finally { wrapWindow.Close(); }
                    // Native popups clamp to the monitor, so keep the geometry fixture on screen.
                    var workArea = SystemParameters.WorkArea;
                    var main = new MainWindow(store, showLogin: false, enableUpdates: false)
                    {
                        Left = workArea.Left, Top = workArea.Top,
                        Width = Math.Min(1000, workArea.Width), Height = Math.Min(700, workArea.Height)
                    };
                    try
                    {
                        main.Show();
                        await main.InitializeAsync();
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        var gradeSection = (Expander)main.FindName("GradeEstimationSection");
                        var gradeRows = (ItemsControl)main.FindName("GradeSettingsRows");
                        var gradePerChild = (CheckBox)main.FindName("GradePerChildSwitch");
                        TextBox GradeBox(GradeEstimationRow row) =>
                            Assert.Single(Within<TextBox>(gradeRows), box => ReferenceEquals(box.DataContext, row));
                        main.ViewModel.OpenSettingsCommand.Execute(null);
                        Assert.False(gradeSection.IsExpanded);
                        gradeSection.IsExpanded = true;
                        Assert.True(main.ViewModel.GradeEnabled);
                        main.UpdateLayout();
                        var sharedRow = Assert.Single(main.ViewModel.GradeRows);
                        var sharedBox = GradeBox(sharedRow);
                        Assert.Equal("0.50", sharedBox.Text);
                        Assert.Equal(28, sharedBox.ActualHeight);
                        Assert.InRange(((StackPanel)sharedBox.Parent).ActualWidth, 120, 132);
                        async Task FinishGradeCommandAsync(ICommand command)
                        {
                            for (var attempt = 0; attempt < 100 && !command.CanExecute(null); attempt++)
                                await Task.Delay(20);
                            Assert.True(command.CanExecute(null));
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        }
                        main.ViewModel.ToggleGradePerChildCommand.Execute(null);
                        await FinishGradeCommandAsync(main.ViewModel.ToggleGradePerChildCommand);
                        Assert.True(main.ViewModel.GradePerChild);
                        Assert.Equal(main.ViewModel.Accounts.Count, gradeRows.Items.Count);
                        Assert.True(gradeRows.Items.Count >= 2);
                        var firstRow = main.ViewModel.GradeRows[0];
                        var otherRow = main.ViewModel.GradeRows[1];
                        var gradeOffsetBox = GradeBox(firstRow);
                        foreach (var row in main.ViewModel.GradeRows)
                            Assert.Contains(Within<TextBlock>(gradeRows), text => text.Text == row.Name);
                        await Assert.ThrowsAsync<ObkException>(() => firstRow.CommitOffsetAsync("1.00"));
                        Assert.True(firstRow.HasError);
                        Assert.False(otherRow.HasError);
                        Assert.True(gradeOffsetBox.Focus());
                        gradeOffsetBox.SetCurrentValue(TextBox.TextProperty, "0,01");
                        Assert.True(GradeBox(otherRow).Focus());
                        for (var attempt = 0; attempt < 100 &&
                            main.ViewModel.Theme.GradeEstimation.Child(firstRow.Owner!).Offset != 0.01m; attempt++)
                            await Task.Delay(20);
                        Assert.Equal(0.01m, main.ViewModel.Theme.GradeEstimation.Child(firstRow.Owner!).Offset);
                        Assert.False(firstRow.HasError);
                        Assert.False(firstRow.DecreaseCommand.CanExecute(null));
                        firstRow.IncreaseCommand.Execute(null);
                        await FinishGradeCommandAsync(firstRow.IncreaseCommand);
                        Assert.Equal("0.02", gradeOffsetBox.Text);
                        Assert.Same(firstRow, main.ViewModel.GradeRows[0]);
                        Assert.Same(gradeOffsetBox, GradeBox(firstRow));
                        Assert.Equal("0.50", GradeBox(otherRow).Text);
                        await firstRow.CommitOffsetAsync("0.99");
                        Assert.False(firstRow.IncreaseCommand.CanExecute(null));
                        otherRow.ToggleCommand.Execute(null);
                        await FinishGradeCommandAsync(otherRow.ToggleCommand);
                        Assert.False(GradeBox(otherRow).IsEnabled);
                        Assert.True(gradeOffsetBox.IsEnabled);
                        main.ViewModel.ToggleGradeEstimationCommand.Execute(null);
                        await FinishGradeCommandAsync(main.ViewModel.ToggleGradeEstimationCommand);
                        Assert.False(gradeOffsetBox.IsEnabled);
                        Assert.False(gradePerChild.IsEnabled);
                        Assert.True(main.ViewModel.GradePerChild);
                        Assert.False(main.ViewModel.ToggleGradePerChildCommand.CanExecute(null));
                        Assert.All(main.ViewModel.GradeRows, row =>
                        {
                            Assert.False(row.ToggleCommand.CanExecute(null));
                            Assert.False(row.IncreaseCommand.CanExecute(null));
                            Assert.False(main.ViewModel.Theme.GradeEstimation.Resolve(row.Owner!).Enabled);
                        });
                        main.ViewModel.ToggleGradeEstimationCommand.Execute(null);
                        await FinishGradeCommandAsync(main.ViewModel.ToggleGradeEstimationCommand);
                        Assert.True(gradeOffsetBox.IsEnabled);
                        Assert.False(GradeBox(otherRow).IsEnabled);
                        Assert.Equal("0.99", gradeOffsetBox.Text);
                        main.ViewModel.ToggleGradePerChildCommand.Execute(null);
                        await FinishGradeCommandAsync(main.ViewModel.ToggleGradePerChildCommand);
                        Assert.Same(sharedRow, Assert.Single(main.ViewModel.GradeRows));
                        Assert.True(GradeBox(sharedRow).IsEnabled);
                        Assert.Equal("0.50", GradeBox(sharedRow).Text);
                        Assert.Equal(0.99m, main.ViewModel.Theme.GradeEstimation.Child(firstRow.Owner!).Offset);
                        await main.ViewModel.Theme.SetGradeEstimationAsync(new());
                        main.ViewModel.CloseSettingsCommand.Execute(null);
                        gradeSection.IsExpanded = false;
                        async Task AssertTitleBarRefreshAsync(MainWindow window, bool checkSync = false)
                        {
                            var button = (Button)window.FindName("SyncButton");
                            var label = (TextBlock)window.FindName("SyncLabel");
                            var title = (TextBlock)window.FindName("ApplicationTitle");
                            var language = (Button)window.FindName("LanguageButton");
                            var actions = Assert.IsType<StackPanel>(button.Parent);
                            Assert.Same(window.ViewModel.RefreshCommand, button.Command);
                            Assert.True(System.Windows.Shell.WindowChrome.GetIsHitTestVisibleInChrome(actions));
                            Assert.Equal(actions.Children.IndexOf(button) + 1, actions.Children.IndexOf(language));
                            Assert.Single(Within<Button>(window), candidate => candidate.Command == window.ViewModel.RefreshCommand);
                            Assert.DoesNotContain(Within<Button>((MarksView)window.FindName("MarksPage")),
                                candidate => candidate.Command == window.ViewModel.Marks.RefreshCommand);
                            Assert.Equal(OBK.App.Localization.AppStrings.MainRefresh, label.Text);
                            Assert.Equal(label.Text, AutomationProperties.GetName(button));
                            var width = window.Width;
                            window.Width = window.MinWidth;
                            window.UpdateLayout();
                            var position = button.TranslatePoint(new Point(), window);
                            Assert.InRange(position.Y, 0, 40 - button.ActualHeight);
                            Assert.True(title.TranslatePoint(new Point(title.ActualWidth, 0), window).X < position.X);
                            Assert.True(position.X + button.ActualWidth <= language.TranslatePoint(new Point(), window).X);
                            Assert.True(label.ActualWidth >= label.DesiredSize.Width);
                            Assert.True(button.Focus());
                            Assert.True(button.IsKeyboardFocused);
                            if (checkSync)
                            {
                                var folder = window.ViewModel.SelectedFolder;
                                window.ViewModel.SelectedFolder = window.ViewModel.Navigation.Single(item => item.Key == "marks");
                                await window.ViewModel.FolderReady;
                                var requestPassword = window.ViewModel.RequestMarksPassword;
                                var password = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
                                window.ViewModel.RequestMarksPassword = _ => password.Task;
                                var refresh = window.ViewModel.RefreshAllAsync();
                                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                                Assert.False(button.IsEnabled);
                                Assert.Equal(OBK.App.Localization.AppStrings.MainRefreshing, label.Text);
                                Assert.Equal(label.Text, AutomationProperties.GetName(button));
                                Assert.True(((TextBlock)window.FindName("SyncIcon")).RenderTransform.HasAnimatedProperties);
                                password.SetResult(null);
                                await refresh;
                                window.ViewModel.RequestMarksPassword = requestPassword;
                                window.ViewModel.SelectedFolder = folder;
                                await window.ViewModel.FolderReady;
                                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                                Assert.True(button.IsEnabled);
                                Assert.Equal(OBK.App.Localization.AppStrings.MainRefresh, label.Text);
                                await Task.Delay(50);
                                Assert.Equal(0, ((RotateTransform)((TextBlock)window.FindName("SyncIcon")).RenderTransform).Angle);
                            }
                            window.Width = width;
                            window.UpdateLayout();
                        }
                        await AssertTitleBarRefreshAsync(main, checkSync: true);
                        var listTitle = (TextBlock)main.FindName("ListTitle");
                        var folderCount = (TextBlock)main.FindName("FolderCountText");
                        var listCaption = (TextBlock)main.FindName("ListCaption");
                        Assert.Same(listTitle.Parent, folderCount.Parent);
                        Assert.Equal(main.ViewModel.FolderCount, folderCount.Text);
                        Assert.Equal(main.ViewModel.FolderDetails, listCaption.Text);
                        Assert.True(folderCount.TranslatePoint(new Point(), main).X > listTitle.TranslatePoint(new Point(), main).X);
                        Assert.Equal(listTitle.TranslatePoint(new Point(0, listTitle.ActualHeight / 2), main).Y,
                            folderCount.TranslatePoint(new Point(0, folderCount.ActualHeight / 2), main).Y, precision: 1);
                        var intervalBox = (ComboBox)main.FindName("RefreshIntervalBox");
                        var automaticTimer = (DispatcherTimer)typeof(MainWindow)
                            .GetField("automaticRefresh", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                            .GetValue(main)!;
                        Assert.Equal(0, intervalBox.SelectedValue);
                        Assert.False(automaticTimer.IsEnabled);
                        foreach (var minutes in new[] { 15, 30, 60, 240, 1440 })
                        {
                            await main.ViewModel.Theme.SetRefreshIntervalAsync(minutes);
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            Assert.Equal(minutes, intervalBox.SelectedValue);
                            Assert.Equal(TimeSpan.FromMinutes(minutes), automaticTimer.Interval);
                            Assert.True(automaticTimer.IsEnabled);
                        }
                        Assert.Empty(store.RememberedLogins());
                        var tickCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                        void RefreshCompleted(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                        {
                            if (args.PropertyName == nameof(MainViewModel.IsSyncing) && !main.ViewModel.IsSyncing)
                                tickCompleted.TrySetResult();
                        }
                        main.ViewModel.PropertyChanged += RefreshCompleted;
                        automaticTimer.Interval = TimeSpan.FromMilliseconds(50);
                        await tickCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));
                        main.ViewModel.PropertyChanged -= RefreshCompleted;
                        Assert.Contains("Sign in needed", main.ViewModel.Status);
                        intervalBox.SelectedValue = 0;
                        Assert.Equal(0, main.ViewModel.Theme.RefreshIntervalMinutes);
                        Assert.False(automaticTimer.IsEnabled);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        void AssertRepositoryLink()
                        {
                            main.ViewModel.OpenSettingsCommand.Execute(null);
                            ((Expander)main.FindName("AboutSection")).IsExpanded = true;
                            main.UpdateLayout();
                            var link = (Hyperlink)main.FindName("RepositoryLink");
                            Assert.Equal("https://github.com/iricigor/OBK", link.NavigateUri.AbsoluteUri);
                            Assert.Equal(SharedStrings.RepositoryLink, new TextRange(link.ContentStart, link.ContentEnd).Text);
                            Assert.True(link.Focus());
                            Assert.True(link.IsKeyboardFocused);
                            var androidLink = (Hyperlink)main.FindName("AndroidCompanionLink");
                            Assert.Equal(HelpLinks.AndroidGuide, androidLink.NavigateUri.AbsoluteUri);
                            Assert.Equal(OBK.App.Localization.AppStrings.AndroidCompanionLink,
                                new TextRange(androidLink.ContentStart, androidLink.ContentEnd).Text);
                            Assert.Equal(OBK.App.Localization.AppStrings.AndroidCompanionLink,
                                AutomationProperties.GetName(androidLink));
                            Assert.True(androidLink.Focus());
                            Assert.True(androidLink.IsKeyboardFocused);
                            Keyboard.ClearFocus();
                            FocusManager.SetFocusedElement(main, null);
                            ((Expander)main.FindName("AboutSection")).IsExpanded = false;
                            main.ViewModel.CloseSettingsCommand.Execute(null);
                        }
                        AssertRepositoryLink();
                        async Task AssertHelpMenuAsync()
                        {
                            await main.ViewModel.FolderReady;
                            await main.ViewModel.MessageReady;
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            var button = (Button)main.FindName("HelpButton");
                            var status = (TextBlock)main.FindName("Status");
                            var version = (TextBlock)main.FindName("UpdateText");
                            var statusBounds = status.TransformToAncestor(main).TransformBounds(new Rect(status.RenderSize));
                            Assert.True(status.ActualWidth > 0);
                            Assert.True(button.TransformToAncestor(main).Transform(new Point()).X >
                                version.TransformToAncestor(main).Transform(new Point(version.ActualWidth, 0)).X);
                            Assert.Equal(SharedStrings.HelpMenuName, AutomationProperties.GetName(button));
                            Assert.True(button.Focus());
                            ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            var menu = button.ContextMenu;
                            Assert.True(menu.IsOpen);
                            Assert.True(menu.IsKeyboardFocusWithin);
                            var actions = menu.Items.OfType<MenuItem>().ToArray();
                            Assert.Equal([HelpLinks.WindowsGuide, HelpLinks.Feedback], actions.Select(item => item.Tag));
                            Assert.Equal([SharedStrings.HelpGetHelp, SharedStrings.HelpFeedback],
                                actions.Select(AutomationProperties.GetName));
                            Assert.True(menu.PointToScreen(new Point(0, menu.ActualHeight)).Y <=
                                button.PointToScreen(new Point()).Y);
                            Assert.InRange(menu.PointToScreen(new Point(menu.ActualWidth, 0)).X -
                                button.PointToScreen(new Point(button.ActualWidth, 0)).X, -2, 2);
                            Assert.Equal(((SolidColorBrush)main.FindResource("Surface")).Color,
                                ((SolidColorBrush)menu.Background).Color);
                            var background = ((SolidColorBrush)menu.Background).Color;
                            foreach (var text in Within<TextBlock>(menu).Where(text => text.FontFamily.Source == "Segoe UI"))
                                Assert.True(Contrast(((SolidColorBrush)text.Foreground).Color, background) >= 4.5);
                            menu.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(menu),
                                Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent });
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            Assert.False(menu.IsOpen);
                            Assert.True(button.IsKeyboardFocused);
                            Assert.Equal(statusBounds, status.TransformToAncestor(main).TransformBounds(new Rect(status.RenderSize)));
                        }
                        await AssertHelpMenuAsync();

                        // Two children open together by default: badges, owner avatars, and opening only by user action.
                        await Task.Run(() =>
                        {
                            var archive = store.LoadArchive("https://school.example", "other", SchoolYear.Current())!;
                            foreach (var (id, day) in new[] { ("fresh", 5), ("fresher", 6) })
                                archive.Folders["received"].Add(new Message
                                {
                                    Id = id, Title = id == "fresh" ? "Fresh notice" : "Fresher notice", Text = "<p>New</p>", Attachments = [],
                                    SentDate = SchoolYear.Current().Start.AddDays(day).ToString("O")
                                });
                            store.SaveArchive("https://school.example", "other", SchoolYear.Current(), "Other account", archive.Folders);
                        });
                        var absenceFixture = new OBK.Verification.InitialDownloadFixture();
                        absenceFixture.ContinueAll();
                        using (var client = new KomensClient("https://school.example", absenceFixture))
                            await client.RefreshAccountAsync("fixture-token", store, "other", () => Task.CompletedTask);
                        // Changing the scope resets the remembered selection, so the newest message is selected again.
                        await main.ViewModel.SelectAccountAsync(main.ViewModel.Accounts.Single(account => account.Login.Username == "test"));
                        Assert.False(main.ViewModel.ShowingAllChildren);
                        await main.ViewModel.SelectAllChildrenAsync();
                        await main.ViewModel.FolderReady;
                        await main.ViewModel.MessageReady;
                        main.UpdateLayout();
                        Assert.True(main.ViewModel.ShowingAllChildren);
                        var allChildrenButton = (Button)main.FindName("AllChildrenButton");
                        Assert.Equal(Visibility.Visible, allChildrenButton.Visibility);
                        Assert.Equal("All children, new: 2", AutomationProperties.GetName(allChildrenButton));
                        Assert.Equal(2, ((ItemsControl)main.FindName("AllChildrenAvatar")).Items.Count);
                        var scopeList = (ListBox)main.FindName("Messages");
                        var folderList = (ListBox)main.FindName("FolderList");
                        ListBoxItem Item(ListBox list, object row) => (ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(row);
                        ListBoxItem NewRow(string id) => Item(scopeList, main.ViewModel.Messages.Single(row => row.Message.Id == id));
                        var inbox = Item(folderList, main.ViewModel.Navigation.Single(folder => folder.Key == "received"));
                        Assert.Equal("Inbox, new: 2", AutomationProperties.GetName(inbox));
                        var fresher = NewRow("fresher");
                        Assert.True(fresher.IsSelected, "The newest message is selected automatically.");
                        Assert.StartsWith("New message: Fresher notice, Other account · ", AutomationProperties.GetName(fresher));
                        static IEnumerable<T> Within<T>(DependencyObject root) where T : DependencyObject
                        {
                            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
                            {
                                var child = VisualTreeHelper.GetChild(root, index);
                                if (child is T match) yield return match;
                                foreach (var nested in Within<T>(child)) yield return nested;
                            }
                        }
                        var originalNavigationExpanded = main.ViewModel.NavigationExpanded;
                        var originalTheme = main.ViewModel.Theme.IsDark;
                        foreach (var dark in new[] { false, true })
                        foreach (var expanded in new[] { true, false })
                        {
                            main.ViewModel.Theme.Apply(dark ? "Dark" : "Light");
                            main.ViewModel.NavigationExpanded = expanded;
                            main.UpdateLayout();
                            var navigationRows = Within<ListBoxItem>(folderList).ToArray();
                            Assert.Equal(["noticeboard", "received", "sent", "excuses", "marks", "absences", "events"],
                                navigationRows.Select(row => ((FolderRow)row.DataContext).Key));
                            var dividers = Within<Border>(folderList)
                                .Where(border => border.Name == "NavigationDivider" && border.IsVisible).ToArray();
                            Assert.Equal(2, dividers.Length);
                            foreach (var divider in dividers)
                            {
                                Assert.False(divider.Focusable);
                                Assert.False(divider.IsHitTestVisible);
                                Assert.True(divider.ActualWidth > 12);
                                Assert.Equal(((SolidColorBrush)main.FindResource("Stroke")).Color,
                                    ((SolidColorBrush)divider.Background).Color);
                                var hit = main.InputHitTest(divider.TranslatePoint(
                                    new Point(divider.ActualWidth / 2, divider.ActualHeight / 2), main));
                                Assert.DoesNotContain(navigationRows,
                                    row => hit is DependencyObject source && row.IsAncestorOf(source));
                            }
                            for (var index = 1; index < navigationRows.Length; index++)
                            {
                                var gap = navigationRows[index].TranslatePoint(new Point(), folderList).Y -
                                    navigationRows[index - 1].TranslatePoint(
                                        new Point(0, navigationRows[index - 1].ActualHeight), folderList).Y;
                                if (index is 1 or 4) Assert.True(gap >= 24, "Distinct navigation groups need breathing room.");
                                else Assert.InRange(gap, 0, 4);
                            }
                            Assert.Same(main.ViewModel.SelectedFolder, folderList.SelectedItem);
                            Assert.Equal(36, inbox.ActualHeight);
                        }
                        main.ViewModel.NavigationExpanded = originalNavigationExpanded;
                        main.ViewModel.Theme.Apply(originalTheme ? "Dark" : "Light");
                        main.UpdateLayout();
                        var previousFolder = main.ViewModel.SelectedFolder;
                        var absences = Within<AbsencesView>(main).Single();
                        main.ViewModel.SelectedFolder = main.ViewModel.Navigation.Single(folder => folder.Key == "absences");
                        await main.ViewModel.FolderReady;
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        main.UpdateLayout();
                        Assert.True(absences.IsVisible);
                        var absenceHeading = Assert.Single(Within<TextBlock>(absences), text =>
                            text.Text == $"{main.ViewModel.AbsencesTitle} · {main.ViewModel.AbsencesViewTitle}");
                        var absenceContainer = Assert.Single(Within<Border>(absences), border =>
                            border.Child is DockPanel && border.IsAncestorOf(absenceHeading));
                        Assert.True(absenceHeading.TranslatePoint(new Point(), absenceContainer).Y >= absenceContainer.Padding.Top);
                        Assert.DoesNotContain(Within<TextBlock>(absences), text => text.Text == main.ViewModel.AbsencesTitle);
                        var bySubject = Assert.IsType<CheckBox>(absences.FindName("BySubject"));
                        var byMonth = Assert.IsType<CheckBox>(absences.FindName("ByMonth"));
                        Assert.Null(absences.FindName("CounterDetails"));
                        Assert.True(byMonth.TranslatePoint(new Point(), absences).X < bySubject.TranslatePoint(new Point(), absences).X);
                        Assert.False(bySubject.IsChecked);
                        Assert.True(byMonth.IsChecked);
                        DataGrid Table(string name) => Assert.Single(Within<DataGrid>(absences), grid => grid.IsVisible && grid.Name == name);
                        IEnumerable<string> Headers(string name) => Table(name).Columns.Select(column => column.Header switch
                        {
                            Border { Child: TextBlock pill } => pill.Text,
                            var header => Assert.IsType<TextBlock>(header).Text
                        });
                        Assert.DoesNotContain(Within<DataGrid>(absences), grid => grid.IsVisible && grid.Name == "SummaryGrid");
                        Assert.Equal(["Month", "Pending", "Approved", "Missed", "Late arrivals", "Early departures", "School activities", "Remote learning"], Headers("DetailGrid"));
                        var months = Table("DetailGrid");
                        var month = Assert.IsType<AbsenceGridItem>(months.Items[0]);
                        Assert.True(month.Row.IsGroup);
                        Assert.DoesNotContain(months.Items.Cast<AbsenceGridItem>(), item => item.IsDay);
                        months.CurrentItem = month;
                        months.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(months),
                            Environment.TickCount, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                        Assert.Equal(month.Row.Days!.Count, months.Items.Cast<AbsenceGridItem>().Count(item => item.IsDay));
                        Assert.True(Assert.IsType<AbsenceGridItem>(months.Items[0]).IsExpanded);
                        byMonth.SetCurrentValue(CheckBox.IsCheckedProperty, false);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        main.UpdateLayout();
                        Assert.Equal("Date", Headers("DetailGrid").First());
                        bySubject.SetCurrentValue(CheckBox.IsCheckedProperty, true);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        main.UpdateLayout();
                        Assert.True(main.ViewModel.AbsencesBySubject);
                        Assert.Equal($"{main.ViewModel.AbsencesTitle} · {main.ViewModel.AbsencesViewTitle}", absenceHeading.Text);
                        Assert.False(byMonth.IsVisible);
                        Assert.Equal(["Subject", "Lessons", "Absences", "Absence rate"], Headers("SummaryGrid"));
                        var subjectTable = Table("DetailGrid");
                        Assert.Equal(["Base count", "Late arrivals", "Early departures", "School activities", "Remote learning"], Headers("DetailGrid"));
                        var subjectRow = Assert.Single(subjectTable.Items.Cast<AbsenceGridItem>(), row => !row.Row.IsTotal);
                        var summaryTable = Table("SummaryGrid");
                        Assert.Single(summaryTable.Items.Cast<AbsenceGridItem>(), row => row.Row.IsTotal);
                        var summaryRow = Assert.Single(summaryTable.Items.Cast<AbsenceGridItem>(), row => !row.Row.IsTotal);
                        Assert.Equal("3", Assert.IsType<TextBlock>(summaryTable.Columns[2].GetCellContent(summaryRow)).Text);
                        Assert.Equal("2", Assert.IsType<TextBlock>(subjectTable.Columns[0].GetCellContent(subjectRow)).Text);
                        var zero = Assert.IsType<TextBlock>(subjectTable.Columns[2].GetCellContent(subjectRow));
                        Assert.Equal(AbsenceTable.Empty, zero.Text);
                        Assert.Equal(main.FindResource("AbsenceMuted"), zero.Foreground);
                        Assert.Equal(AbsenceRateLevel.Warning, subjectRow.Row.RateLevel);
                        Assert.True(subjectTable.Columns[0].CanUserSort);
                        Assert.False(subjectTable.Columns[2].CanUserSort);
                        Assert.False(summaryTable.Columns[0].CanUserSort);
                        var baseHeader = Within<DataGridColumnHeader>(subjectTable).First(header => header.Column == subjectTable.Columns[0]);
                        typeof(DataGridColumnHeader).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                            .Invoke(baseHeader, null);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        main.UpdateLayout();
                        Assert.Equal("Base count \u25BE", Headers("DetailGrid").First());
                        Assert.Equal(["Subject", "Lessons", "Absences", "Absence rate"], Headers("SummaryGrid"));
                        Assert.Equal(2, main.ViewModel.AbsenceSections.Count());
                        main.ViewModel.SelectedFolder = previousFolder;
                        await main.ViewModel.FolderReady;
                        Assert.False(absences.IsVisible);

                        // Events: the child's upcoming dates first, then school-wide and past dates on request, with a detail pane.
                        var eventsView = Within<EventsView>(main).Single();
                        var events = main.ViewModel.Events;
                        main.ViewModel.SelectedFolder = main.ViewModel.Navigation.Single(folder => folder.Key == "events");
                        await main.ViewModel.FolderReady;
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        main.UpdateLayout();
                        Assert.True(eventsView.IsVisible);
                        Assert.False(main.ViewModel.ShowMessages);
                        Assert.Equal(OBK.App.Localization.AppStrings.ScopeAllChildren, ((TextBlock)eventsView.FindName("EventsTitle")).Text);
                        Assert.Contains(SharedStrings.EventsNotDownloaded, ((TextBlock)eventsView.FindName("EventsNotices")).Text);
                        Assert.Equal(["Class trip to the botanical garden"], events.Rows.Select(row => row.Title));
                        var eventList = (ListBox)eventsView.FindName("EventsList");
                        Assert.Same(events.Rows[0], eventList.SelectedItem);
                        Assert.Equal("Class trip to the botanical garden", ((TextBlock)eventsView.FindName("EventTitle")).Text);
                        Assert.Equal("Meet at the main entrance.\nBring a snack and a raincoat.",
                            ((TextBlock)eventsView.FindName("EventDescription")).Text);
                        Assert.Equal(["1. A", "Eva Svobodova"],
                            ((ItemsControl)eventsView.FindName("EventFields")).Items.Cast<EventField>().Take(2).Select(field => field.Value));
                        Assert.Contains(Within<TextBlock>((Border)eventsView.FindName("EventDetails")), text =>
                            text.IsVisible && AutomationProperties.GetName(text) == "School event");
                        var eventOwner = Assert.Single(events.Rows[0].Owners);
                        Assert.True(eventOwner.Concerns);
                        var tripItem = Item(eventList, events.Rows[0]);
                        Assert.Contains(Within<TextBlock>(tripItem), text => text.Text == eventOwner.Name && text.IsVisible);
                        Assert.Equal(events.Rows[0].AccessibleName, AutomationProperties.GetName(tripItem));
                        ((CheckBox)eventsView.FindName("EventsShowAll")).SetCurrentValue(CheckBox.IsCheckedProperty, true);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Assert.Equal(["Class trip to the botanical garden", "School open day", "Science workshop"],
                            events.Rows.Select(row => row.Title));
                        Assert.Same(events.Rows[0], events.Selected);
                        Assert.False(Assert.Single(events.Rows[1].Owners).Concerns);
                        Assert.Equal(SharedStrings.EventsAllDay, events.Rows[1].TimeText);
                        ((CheckBox)eventsView.FindName("EventsShowPast")).SetCurrentValue(CheckBox.IsCheckedProperty, true);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        main.UpdateLayout();
                        Assert.Equal(["Science workshop", "Autumn assembly"], events.Rows.Where(row => row.IsPast).Select(row => row.Title));
                        eventList.SelectedItem = events.Rows.Single(row => row.IsPast && row.Title == "Science workshop");
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        main.UpdateLayout();
                        Assert.Equal([true, false], ((ItemsControl)eventsView.FindName("EventDates")).Items.Cast<EventDate>()
                            .Select(date => date.Selected));
                        events.ShowPast = false;
                        events.ShowAllSchoolEvents = false;
                        main.ViewModel.SelectedFolder = previousFolder;
                        await main.ViewModel.FolderReady;
                        Assert.False(eventsView.IsVisible);
                        foreach (var (from, to, key) in new[]
                        {
                            ("noticeboard", "received", Key.Down),
                            ("excuses", "marks", Key.Down),
                            ("marks", "excuses", Key.Up)
                        })
                        {
                            folderList.SelectedItem = main.ViewModel.Navigation.Single(folder => folder.Key == from);
                            await main.ViewModel.FolderReady;
                            main.UpdateLayout();
                            var row = Item(folderList, folderList.SelectedItem);
                            Assert.True(row.Focus());
                            row.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(row),
                                Environment.TickCount, key) { RoutedEvent = Keyboard.KeyDownEvent });
                            Assert.Equal(to, main.ViewModel.SelectedFolder!.Key);
                            await main.ViewModel.FolderReady;
                        }
                        folderList.SelectedItem = main.ViewModel.Navigation.Single(folder => folder.Key == "received");
                        await main.ViewModel.FolderReady;
                        await main.ViewModel.MessageReady;
                        main.UpdateLayout();
                        fresher = NewRow("fresher");
                        var freshRow = (MessageRow)fresher.DataContext;
                        var date = Within<TextBlock>(fresher).Single(text => text.Text == freshRow.ShortSent);
                        Assert.Equal(((SolidColorBrush)main.FindResource("Accent")).Color, ((SolidColorBrush)date.Foreground).Color);
                        Assert.Equal(FontWeights.SemiBold, date.FontWeight);
                        Assert.Contains(Within<Border>(fresher), border => border.Width == 24 && border.IsVisible);
                        fresher.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                        {
                            RoutedEvent = Mouse.PreviewMouseUpEvent
                        });
                        main.UpdateLayout();
                        Assert.False(freshRow.IsNew, "Clicking the automatically selected message opens it.");
                        Assert.Equal("All children, new: 1", AutomationProperties.GetName(allChildrenButton));
                        Assert.Equal("Inbox, new: 1", AutomationProperties.GetName(inbox));
                        Assert.Equal(FontWeights.Normal, date.FontWeight);
                        NewRow("fresh").IsSelected = true;
                        await main.ViewModel.MessageReady;
                        Assert.False(main.ViewModel.SelectedMessage!.IsNew, "Selecting a message in the list opens it.");
                        Assert.Equal("All children", AutomationProperties.GetName(allChildrenButton));
                        await main.ViewModel.OpenedSaved;
                        var groupBox = (ComboBox)main.FindName("GroupBox");
                        main.ViewModel.Grouping = ListGrouping.Child;
                        await main.ViewModel.FolderReady;
                        Assert.Equal(ListGrouping.Child, groupBox.SelectedValue);
                        await main.ViewModel.SelectAccountAsync(main.ViewModel.Accounts.Single(account => account.Login.Username == "test"));
                        await main.ViewModel.FolderReady;
                        await main.ViewModel.MessageReady;
                        Assert.False(main.ViewModel.ShowingAllChildren);
                        Assert.Equal(ListGrouping.None, main.ViewModel.Grouping);
                        Assert.Equal(ListGrouping.None, groupBox.SelectedValue);
                        Assert.DoesNotContain(groupBox.Items.Cast<DisplayOption<ListGrouping>>(), option => option.Value == ListGrouping.Child);
                        var ribbon = (Button)main.FindName("BuildRibbon");
                        var ribbonArea = (Canvas)main.FindName("BuildRibbonArea");
                        var readingPane = (Border)main.FindName("ReadingPane");
                        var timestamp = (TextBlock)main.FindName("BuildRibbonTimestamp");
                        Assert.Equal(BuildIdentity.Current.IsLocal ? Visibility.Visible : Visibility.Collapsed, ribbonArea.Visibility);
                        Assert.Equal(BuildIdentity.Current.TimestampText, timestamp.Text);
                        if (BuildIdentity.Current.IsLocal)
                        {
                            main.Width = 880;
                            main.Height = 620;
                            main.UpdateLayout();
                            var bounds = ribbonArea.TransformToAncestor(main).TransformBounds(new Rect(ribbonArea.RenderSize));
                            var maximize = (Button)main.FindName("MaximizeButton");
                            var captionBounds = maximize.TransformToAncestor(main).TransformBounds(new Rect(maximize.RenderSize));
                            Assert.True(bounds.Top >= captionBounds.Bottom);
                            var timestampBounds = timestamp.TransformToAncestor(ribbonArea).TransformBounds(new Rect(timestamp.RenderSize));
                            Assert.True(new Rect(ribbonArea.RenderSize).Contains(timestampBounds));
                            Assert.True(timestamp.DesiredSize.Width <= ribbon.ActualWidth - ribbon.Padding.Left - ribbon.Padding.Right);
                            var labelHit = Assert.IsAssignableFrom<DependencyObject>(main.InputHitTest(
                                timestamp.TranslatePoint(new Point(timestamp.ActualWidth / 2, timestamp.ActualHeight / 2), main)));
                            Assert.True(ribbon.IsAncestorOf(labelHit));
                            var transparentHit = Assert.IsAssignableFrom<DependencyObject>(main.InputHitTest(
                                ribbonArea.TranslatePoint(new Point(8, 120), main)));
                            Assert.False(ribbon.IsAncestorOf(transparentHit));
                            void AssertOverlayDoesNotShift(FrameworkElement content)
                            {
                                var before = content.TransformToAncestor(main).TransformBounds(new Rect(content.RenderSize));
                                ribbonArea.Visibility = Visibility.Collapsed;
                                main.UpdateLayout();
                                Assert.Equal(before, content.TransformToAncestor(main).TransformBounds(new Rect(content.RenderSize)));
                                ribbonArea.Visibility = Visibility.Visible;
                                main.UpdateLayout();
                            }
                            AssertOverlayDoesNotShift(readingPane);
                            main.ViewModel.OpenSettingsCommand.Execute(null);
                            main.UpdateLayout();
                            AssertOverlayDoesNotShift((ScrollViewer)main.FindName("SettingsPage"));
                            main.ViewModel.CloseSettingsCommand.Execute(null);
                            main.UpdateLayout();
                            Assert.True(ribbon.Focus());
                            Assert.True(ribbon.IsKeyboardFocused);
                        }
                        var handle = new WindowInteropHelper(main).Handle;
                        void AssertNativeRounding()
                        {
                            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
                            Assert.Equal(0, DwmGetWindowAttribute(handle, 33, out var preference, sizeof(int)));
                            Assert.Equal(2, preference);
                            var region = CreateRectRgn(0, 0, 0, 0);
                            Assert.NotEqual(IntPtr.Zero, region);
                            try
                            {
                                // Even a rectangular WPF window region blocks compositor rounding.
                                Assert.Equal(0, GetWindowRgn(handle, region));
                            }
                            finally { Assert.True(DeleteObject(region)); }
                        }
                        AssertNativeRounding();
                        main.Width = 1000;
                        main.Height = 700;
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        AssertNativeRounding();
                        if (BuildIdentity.Current.IsLocal)
                        {
                            var beforeDismissal = readingPane.TransformToAncestor(main).TransformBounds(new Rect(readingPane.RenderSize));
                            var invoke = (IInvokeProvider)new ButtonAutomationPeer(ribbon).GetPattern(PatternInterface.Invoke);
                            invoke.Invoke();
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            Assert.Equal(Visibility.Collapsed, ribbonArea.Visibility);
                            Assert.Equal(beforeDismissal, readingPane.TransformToAncestor(main).TransformBounds(new Rect(readingPane.RenderSize)));
                            var reopened = new MainWindow(store, showLogin: false, enableUpdates: false);
                            try
                            {
                                reopened.Show();
                                Assert.Equal(Visibility.Collapsed, ((Canvas)reopened.FindName("BuildRibbonArea")).Visibility);
                            }
                            finally { reopened.Close(); }
                        }
                        main.MaximizeCommand.Execute(null);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Assert.Equal(WindowState.Maximized, main.WindowState);
                        main.MaximizeCommand.Execute(null);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Assert.Equal(WindowState.Normal, main.WindowState);
                        AssertNativeRounding();
                        await main.ViewModel.Theme.ToggleAsync();
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        AssertNativeRounding();

                        var readerFolders = Folders.Empty();
                        Message ReaderMessage(string id, string title, int day) => new()
                        {
                            Id = id, Title = title, Text = "<p>Reader surface fixture</p>",
                            SentDate = SchoolYear.Current().Start.AddDays(day).ToString("O"),
                            Sender = System.Text.Json.JsonSerializer.SerializeToElement(new { Name = "Test Teacher" }),
                            Read = true, Attachments = []
                        };
                        readerFolders["received"].Add(ReaderMessage("original", "Reader shades", 1));
                        readerFolders["received"][0].Attachments.Add(new Attachment { Id = "reader-file", Name = "schedule.pdf" });
                        readerFolders["received"].Add(ReaderMessage("unrelated", "Separate notice", 3));
                        readerFolders["sent"].Add(ReaderMessage("reply", "Re: Reader shades", 2));
                        await Task.Run(() => store.SaveArchive("https://school.example", "reader-shades",
                            SchoolYear.Current(), "Reader test school", readerFolders));
                        await main.ViewModel.ActivateAccountAsync("https://school.example", "reader-shades");
                        await main.ViewModel.FolderReady;
                        main.ViewModel.SelectedMessage = main.ViewModel.Messages.Single(row => row.Message.Id == "original");
                        await main.ViewModel.MessageReady;
                        var header = (Border)main.FindName("MessageHeader");
                        var band = (Border)main.FindName("RelatedBand");
                        var attachmentBand = (Border)main.FindName("AttachmentBand");
                        var attachmentPanel = (StackPanel)main.FindName("AttachmentPanel");
                        var contentReader = (RichTextBox)main.FindName("ContentReader");
                        Assert.Same(attachmentBand, attachmentPanel.Parent);
                        Assert.False(attachmentBand.IsAncestorOf(contentReader));
                        var relatedPanel = (StackPanel)main.FindName("RelatedPanel");
                        var relatedItems = Assert.IsType<ItemsControl>(relatedPanel.Children[1]);
                        var messageList = (ListBox)main.FindName("Messages");
                        static IEnumerable<ListBoxItem> RowContainers(DependencyObject root)
                        {
                            if (root is ListBoxItem row) yield return row;
                            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
                                foreach (var child in RowContainers(VisualTreeHelper.GetChild(root, index)))
                                    yield return child;
                        }
                        Assert.True(main.ViewModel.HasRelated);
                        foreach (var mode in new[] { "Light", "Dark" })
                        {
                            main.ViewModel.Theme.Apply(mode);
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            await AssertHelpMenuAsync();
                            main.UpdateLayout();
                            var rows = RowContainers(messageList).ToArray();
                            Assert.Equal(2, rows.Length);
                            var striped = Assert.Single(rows, row => ((MessageRow)row.DataContext).IsAlternate);
                            var stripe = ((SolidColorBrush)main.FindResource("ListAlternateSurface")).Color;
                            Assert.Equal(stripe, ((SolidColorBrush)striped.Background).Color);
                            var selected = Assert.Single(rows, row => row.IsSelected);
                            var selectedChrome = (Border)selected.Template.FindName("Chrome", selected);
                            Assert.Equal(((SolidColorBrush)main.FindResource("Selection")).Color,
                                ((SolidColorBrush)selectedChrome.Background).Color);
                            Assert.True(Contrast(((SolidColorBrush)main.FindResource("TextSecondary")).Color, stripe) >= 4.5);
                            Assert.Equal(Visibility.Visible, band.Visibility);
                            Assert.Equal(Visibility.Visible, attachmentBand.Visibility);
                            Assert.Equal(band.ActualWidth, attachmentBand.ActualWidth);
                            var attachmentSurface = ((SolidColorBrush)attachmentBand.Background).Color;
                            Assert.NotEqual(((SolidColorBrush)readingPane.Background).Color, attachmentSurface);
                            Assert.NotEqual(((SolidColorBrush)header.Background).Color, ((SolidColorBrush)band.Background).Color);
                            Assert.Equal(header.ActualWidth, band.ActualWidth);
                            Assert.True(header.ActualWidth > 0);
                            Assert.Equal(new CornerRadius(7, 7, 0, 0), header.CornerRadius);
                            var secondary = (SolidColorBrush)main.FindResource("MessageHeaderSecondary");
                            var primary = (SolidColorBrush)main.FindResource("TextPrimary");
                            var accent = (SolidColorBrush)main.FindResource("Accent");
                            var relatedLink = (SolidColorBrush)main.FindResource("RelatedLink");
                            Assert.True(Contrast(primary.Color, attachmentSurface) >= 4.5);
                            Assert.True(Contrast(accent.Color, attachmentSurface) >= 4.5);
                            Assert.True(Contrast(primary.Color, ((SolidColorBrush)header.Background).Color) >= 4.5);
                            Assert.True(Contrast(secondary.Color, ((SolidColorBrush)header.Background).Color) >= 4.5);
                            Assert.True(Contrast(secondary.Color, ((SolidColorBrush)band.Background).Color) >= 4.5);
                            foreach (var surfaceKey in new[] { "MessageHeaderSurface", "Hover", "Selection" })
                                Assert.True(Contrast(relatedLink.Color, ((SolidColorBrush)main.FindResource(surfaceKey)).Color) >= 4.5,
                                    $"{mode} related links must remain readable on {surfaceKey}.");
                            var presenter = Assert.IsType<ContentPresenter>(relatedItems.ItemContainerGenerator.ContainerFromIndex(0));
                            var relatedButton = Assert.IsType<Button>(VisualTreeHelper.GetChild(presenter, 0));
                            Assert.True(relatedButton.Focus());
                            Assert.True(relatedButton.IsKeyboardFocused);
                            var chrome = Assert.IsType<Border>(VisualTreeHelper.GetChild(relatedButton, 0));
                            Assert.Equal(accent.Color, ((SolidColorBrush)chrome.BorderBrush).Color);
                            Assert.True(Contrast(accent.Color, ((SolidColorBrush)band.Background).Color) >= 3);
                        }
                        var previousDensity = main.ViewModel.Theme.ListDensity;
                        var previousReadingSize = main.ViewModel.Theme.ReadingSize;
                        await main.ViewModel.Theme.SetReadingSizeAsync("Medium");
                        OBK.Verification.MarksFixture.Prepare(store, store.KnownLogins());
                        await main.ViewModel.ActivateAccountAsync("https://school.example", "reader-shades");
                        var marksList = (ListBox)((MarksView)main.FindName("MarksPage")).FindName("MarksList");
                        var heights = new Dictionary<string, double>();
                        foreach (var density in new[] { "Relaxed", "Compact" })
                        {
                            await main.ViewModel.Theme.SetListDensityAsync(density);
                            main.ViewModel.SelectedFolder = main.ViewModel.Navigation.Single(folder => folder.Key == "received");
                            await main.ViewModel.FolderReady;
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            var messageHeight = RowContainers(messageList).First().ActualHeight;
                            main.ViewModel.SelectedFolder = main.ViewModel.Navigation.Single(folder => folder.Key == "marks");
                            await main.ViewModel.FolderReady;
                            Assert.Equal(9, main.ViewModel.Marks.TotalCount);
                            var marksPage = (MarksView)main.FindName("MarksPage");
                            var marksTitle = (TextBlock)marksPage.FindName("MarksTitleText");
                            var marksTitleLink = (Button)marksPage.FindName("MarksTitleLink");
                            var marksCount = (TextBlock)marksPage.FindName("MarksCountText");
                            main.UpdateLayout();
                            var marksSearch = (TextBox)marksPage.FindName("MarksSearchBox");
                            var messageSearch = (TextBox)main.FindName("SearchBox");
                            Assert.Equal(messageSearch.Padding, marksSearch.Padding);
                            Assert.Equal(messageSearch.ActualHeight, marksSearch.ActualHeight, precision: 1);
                            Assert.Equal("9 assessments", marksCount.Text);
                            Assert.Same(marksTitleLink.Parent, marksCount.Parent);
                            Assert.True(marksCount.TranslatePoint(new Point(), main).X > marksTitle.TranslatePoint(new Point(), main).X);
                            Assert.Equal(marksTitle.TranslatePoint(new Point(0, marksTitle.ActualHeight / 2), main).Y,
                                marksCount.TranslatePoint(new Point(0, marksCount.ActualHeight / 2), main).Y, precision: 1);
                            foreach (var recent in new[] { false, true })
                            {
                                main.ViewModel.Marks.IsRecent = recent;
                                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                                main.UpdateLayout();
                                var rows = RowContainers(marksList).ToArray();
                                Assert.NotEmpty(rows);
                                Assert.All(rows, row => Assert.Equal(messageHeight, row.ActualHeight, precision: 1));
                                Assert.All(rows, row => Assert.DoesNotContain(Within<Border>(row), avatar => avatar.Width == 24 && avatar.IsVisible));
                                Assert.All(rows, row => Assert.DoesNotContain(Within<TextBlock>(row), text => text.Text == SharedStrings.MarksNew));
                                var striped = rows.First(row => ((MarksEntry)row.DataContext).IsAlternate);
                                Assert.Equal(((SolidColorBrush)main.FindResource("ListAlternateSurface")).Color,
                                    ((SolidColorBrush)striped.Background).Color);
                                main.ViewModel.Marks.SelectedEntry = (MarksEntry)rows[0].DataContext;
                                main.UpdateLayout();
                                var chrome = (Border)rows[0].Template.FindName("Chrome", rows[0]);
                                Assert.Equal(((SolidColorBrush)main.FindResource("Selection")).Color, ((SolidColorBrush)chrome.Background).Color);
                                Assert.Contains(Within<TextBlock>(rows[0]), text => text.Text == ((MarksEntry)rows[0].DataContext).Value &&
                                    text.FontSize == (double)application.Resources["ListSubjectSize"]);
                                heights[density] = rows[0].ActualHeight;
                            }
                        }
                        Assert.True(heights["Compact"] < heights["Relaxed"]);
                        var compactPage = (MarksView)main.FindName("MarksPage");
                        var marksBinding = Assert.IsType<System.Windows.Data.Binding>(
                            System.Windows.Data.BindingOperations.GetBindingBase(compactPage, FrameworkElement.DataContextProperty));
                        var previousHeight = main.Height;
                        var previousWidth = main.Width;
                        var previousRecent = main.ViewModel.Marks.IsRecent;
                        var messageColumn = Assert.IsType<ColumnDefinition>(main.FindName("MessageColumn"));
                        var previousColumn = messageColumn.Width;
                        var compactScope = new[]
                        {
                            new Login("https://layout.example", "one", ChildName: "Fictional pupil with a deliberately long name"),
                            new Login("https://layout.example", "two", ChildName: "Second pupil"),
                            new Login("https://layout.example", "three", ChildName: "Third pupil")
                        };
                        foreach (var owner in compactScope)
                            store.SaveMarks(owner.Url, owner.Username, new(new MarksData
                            {
                                Subjects = Enumerable.Range(1, 5).Select(grade => new SubjectMarks
                                {
                                    Subject = new() { Id = "grade-" + grade, Name = "Subject " + grade },
                                    AverageText = grade.ToString(CultureInfo.InvariantCulture),
                                    Marks = [new()
                                    {
                                        Id = "assessment", SubjectId = "grade-" + grade, Caption = "Fictional assessment",
                                        MarkText = grade.ToString(CultureInfo.InvariantCulture), Weight = 1,
                                        MarkDate = "2026-11-27T12:00:00Z", EditDate = "2026-11-27T12:00:00Z"
                                    }]
                                }).ToList()
                            }, null));
                        var compactModel = new MarksViewModel(store, error => throw new Exception(error),
                            () => Task.CompletedTask, () => true);
                        await compactModel.LoadAsync(compactScope);
                        try
                        {
                            compactPage.DataContext = compactModel;
                            main.Height = 640;
                            main.Width = 1000;
                            messageColumn.Width = new GridLength(340);
                            await main.ViewModel.Theme.SetListDensityAsync("Relaxed");
                            foreach (var mode in new[] { "Light", "Dark" })
                            {
                                main.ViewModel.Theme.Apply(mode);
                                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                                main.UpdateLayout();
                                var links = (ItemsControl)compactPage.FindName("ChildOverviewLinks");
                                var summaries = Within<Button>(links).Where(button => button.DataContext is ChildMarksOverview).ToArray();
                                Assert.Equal(3, summaries.Length);
                                Assert.All(summaries, summary =>
                                {
                                    Assert.InRange(summary.ActualHeight, 32, 64);
                                    var header = Assert.IsType<Grid>(Assert.IsType<StackPanel>(summary.Content).Children[0]);
                                    var name = Assert.IsType<TextBlock>(header.Children[0]);
                                    var action = Assert.IsType<TextBlock>(header.Children[1]);
                                    Assert.Equal(SharedStrings.MarksShowOverview, action.Text);
                                    Assert.Equal(name.TranslatePoint(new Point(), summary).Y, action.TranslatePoint(new Point(), summary).Y, precision: 1);
                                    Assert.True(action.TranslatePoint(new Point(), summary).X > name.TranslatePoint(new Point(), summary).X);
                                    Assert.True(action.TranslatePoint(new Point(action.ActualWidth, 0), header).X <= header.ActualWidth);
                                });
                                var status = (TextBlock)compactPage.FindName("MarksStatus");
                                Assert.Equal(Visibility.Collapsed, status.Visibility);
                                var tabs = (StackPanel)compactPage.FindName("MarksTabs");
                                var searchBox = (TextBox)compactPage.FindName("MarksSearchBox");
                                Assert.InRange(tabs.TranslatePoint(new Point(), compactPage).Y -
                                    searchBox.TranslatePoint(new Point(0, searchBox.ActualHeight), compactPage).Y, 0, 6);
                                var lastGauge = Within<GradeChartView>(summaries[^1]).Last();
                                var compactFirstRow = RowContainers(marksList).First();
                                Assert.InRange(compactFirstRow.TranslatePoint(new Point(), compactPage).Y -
                                    lastGauge.TranslatePoint(new Point(0, lastGauge.ActualHeight), compactPage).Y, 0, 16);
                                Assert.True(marksList.ActualHeight >= 4 * compactFirstRow.ActualHeight,
                                    $"List height {marksList.ActualHeight}, row height {compactFirstRow.ActualHeight}, summaries height {links.ActualHeight}.");
                                var relaxedRowHeights = RowContainers(marksList).ToDictionary(row => row, row => row.ActualHeight);
                                compactModel.RoundSubjectAverages = true;
                                main.UpdateLayout();
                                foreach (var (row, height) in relaxedRowHeights) Assert.Equal(height, row.ActualHeight);
                                foreach (var grade in Enumerable.Range(1, 5))
                                {
                                    var entry = compactModel.Entries.First(entry => entry.RoundedValue == grade.ToString(CultureInfo.InvariantCulture));
                                    marksList.ScrollIntoView(entry);
                                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                                    main.UpdateLayout();
                                    var row = Assert.IsType<ListBoxItem>(marksList.ItemContainerGenerator.ContainerFromItem(entry));
                                    var coloredGrade = Within<TextBlock>(row).Single(text => text.Name == "RoundedSubjectMark");
                                    Assert.Equal(entry.RoundedValue, coloredGrade.Text);
                                    Assert.Same(application.Resources["Grade" + grade], coloredGrade.Foreground);
                                    Assert.Equal(grade == 1 ? FontWeights.Bold : FontWeights.Normal, coloredGrade.FontWeight);
                                }
                                marksList.ScrollIntoView(compactModel.Entries.First());
                                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                                main.UpdateLayout();
                                compactModel.RoundSubjectAverages = false;
                                main.UpdateLayout();
                                foreach (var (row, height) in relaxedRowHeights) Assert.Equal(height, row.ActualHeight);
                                compactModel.Status = "Fictional refresh status";
                                main.UpdateLayout();
                                Assert.True(status.IsVisible);
                                Assert.Equal(compactModel.Status, status.Text);
                                compactModel.Status = "";
                            }
                        }
                        finally
                        {
                            compactPage.SetBinding(FrameworkElement.DataContextProperty, marksBinding);
                            main.Height = previousHeight;
                            main.Width = previousWidth;
                            messageColumn.Width = previousColumn;
                            await main.ViewModel.Theme.SetListDensityAsync("Compact");
                            main.UpdateLayout();
                            main.ViewModel.Marks.IsRecent = previousRecent;
                        }
                        main.ViewModel.Marks.Grouping = MarksGrouping.Subject;
                        main.ViewModel.Marks.Sort = MarksSort.Title;
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        main.UpdateLayout();
                        var groupedHeaders = Within<ToggleButton>(marksList).Where(toggle => toggle.Name == "GroupHeader").ToArray();
                        Assert.NotEmpty(groupedHeaders);
                        Assert.All(groupedHeaders, header => Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(header))));
                        var groupHeader = groupedHeaders[0];
                        var groupItems = (ItemsPresenter)((GroupItem)groupHeader.TemplatedParent).Template.FindName("GroupItems", (GroupItem)groupHeader.TemplatedParent);
                        var selectedBeforeCollapse = main.ViewModel.Marks.SelectedAssessment;
                        groupHeader.IsChecked = false;
                        main.UpdateLayout();
                        Assert.Equal(Visibility.Collapsed, groupItems.Visibility);
                        Assert.Same(selectedBeforeCollapse, main.ViewModel.Marks.SelectedAssessment);
                        groupHeader.IsChecked = true;
                        main.UpdateLayout();
                        Assert.Equal(Visibility.Visible, groupItems.Visibility);
                        main.ViewModel.Marks.Grouping = MarksGrouping.None;
                        main.ViewModel.Marks.Sort = MarksSort.Date;
                        var marksView = (MarksView)main.FindName("MarksPage");
                        var barsToggle = (ToggleButton)marksView.FindName("BarsToggle");
                        var graphToggle = (ToggleButton)marksView.FindName("GraphToggle");
                        var barsChart = (GradeChartView)marksView.FindName("AssessmentBars");
                        var historyChart = (GradeChartView)marksView.FindName("AverageHistory");
                        var assessmentsScroll = (ScrollViewer)marksView.FindName("AssessmentsScroll");
                        Assert.DoesNotContain(barsChart, Within<GradeChartView>(assessmentsScroll));
                        Assert.DoesNotContain(historyChart, Within<GradeChartView>(assessmentsScroll));
                        Assert.DoesNotContain(barsToggle, Within<ToggleButton>(assessmentsScroll));
                        Assert.DoesNotContain(graphToggle, Within<ToggleButton>(assessmentsScroll));
                        var marksVm = main.ViewModel.Marks;
                        marksVm.IsRecent = false;
                        marksVm.ShowGraph = true;
                        marksVm.Search = "2";
                        var preservedRows = marksVm.Entries;
                        var unreadBeforeOverview = marksVm.NewCount;
                        marksView.Height = 320;
                        foreach (var mode in new[] { "Light", "Dark" })
                        {
                            main.ViewModel.Theme.Apply(mode);
                            marksVm.SelectedEntry = marksVm.OverviewSubjects.First(entry => entry.CanSimulate);
                            Assert.False(marksVm.RoundSubjectAverages);
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            var simulate = (ToggleButton)marksView.FindName("SimulateToggle");
                            Assert.True(simulate.IsVisible);
                            Assert.Equal(SharedStrings.SimulationOpen, AutomationProperties.GetName(simulate));
                            Assert.Same(marksView.FindName("GraphToggle"), ((Panel)simulate.Parent).Children[1]);
                            var simulationBars = (GradeChartView)marksView.FindName("SimulationBars");
                            var simulationPanel = (MarkSimulationView)marksView.FindName("SimulationPanel");
                            Assert.False(simulationBars.IsVisible);
                            simulate.IsChecked = true;
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            Assert.True(marksVm.ShowSimulation);
                            Assert.False(marksVm.ShowGraph);
                            Assert.True(simulationBars.IsVisible);
                            Assert.Equal(((FrameworkElement)marksView.FindName("AssessmentBars")).Parent, simulationBars.Parent);
                            Assert.True(simulationPanel.IsVisible);
                            Assert.Same(marksVm.Simulation, simulationPanel.DataContext);
                            Assert.Contains(simulationPanel, Within<MarkSimulationView>((ScrollViewer)marksView.FindName("AssessmentsScroll")));
                            Assert.Equal(MarkSimulation.BarId, simulationBars.Grades!.Items[^1].Mark.Id);
                            Assert.Equal(marksVm.SelectedSubject!.Subject.Marks.Count + 1, simulationBars.Grades.Items.Count);
                            var grade1 = (RadioButton)simulationPanel.FindName("SimulationGrade1");
                            grade1.IsChecked = true;
                            var weightInput = (TextBox)simulationPanel.FindName("SimulationWeight");
                            var weightHost = (FrameworkElement)weightInput.Template.FindName("PART_ContentHost", weightInput);
                            Assert.Equal(marksVm.Simulation!.InitialWeight.ToString(CultureInfo.InvariantCulture), weightInput.Text);
                            Assert.True(weightHost.ActualHeight >= weightInput.FontSize * weightInput.FontFamily.LineSpacing - 0.5,
                                $"Weight text area is {weightHost.ActualHeight:0.#} px tall.");
                            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)marksView.FindName("SubjectAssessments")).Visibility);
                            Assert.True(((FrameworkElement)simulationPanel.FindName("SimulationResultCard")).IsVisible);
                            weightInput.Text = "17";
                            weightInput.GetBindingExpression(TextBox.TextProperty).UpdateSource();
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            Assert.Equal(1, marksVm.Simulation!.Grade);
                            Assert.Equal("17", marksVm.Simulation.WeightText);
                            Assert.NotNull(marksVm.Simulation.Result);
                            Assert.Equal(17, simulationBars.Grades!.Items[^1].Mark.Weight);
                            Assert.Equal(1m, simulationBars.Grades.Items[^1].Grade);
                            Assert.Equal(marksVm.Simulation.ResultAverageText, ((System.Windows.Documents.Run)simulationPanel.FindName("SimulationAverage")).Text);
                            var semesterText = (System.Windows.Documents.Run)simulationPanel.FindName("SimulationSemester");
                            Assert.Equal(marksVm.Simulation.ResultSemesterText, semesterText.Text);
                            Assert.Same(simulationPanel.FindName("SimulationSemesterLine"), semesterText.Parent);
                            Assert.Same(application.Resources["Grade" + marksVm.Simulation.ResultBand], semesterText.Foreground);
                            var increase = (Button)simulationPanel.FindName("WeightIncrease");
                            increase.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            Assert.Equal("18", weightInput.Text);
                            ((Button)simulationPanel.FindName("WeightDecrease")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            Assert.Equal("17", weightInput.Text);
                            weightInput.Text = "0";
                            weightInput.GetBindingExpression(TextBox.TextProperty).UpdateSource();
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            Assert.Null(marksVm.Simulation.Result);
                            Assert.Equal(SharedStrings.SimulationWeightError,
                                ((TextBlock)simulationPanel.FindName("SimulationError")).Text);
                            ((Button)simulationPanel.FindName("SimulationReset")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            Assert.Null(marksVm.Simulation.Grade);
                            Assert.False(grade1.IsChecked);
                            var modeLine = (FrameworkElement)marksView.FindName("SimulationModeLine");
                            var modeNew = (FrameworkElement)marksView.FindName("SimulationModeNew");
                            var modeErase = (FrameworkElement)marksView.FindName("SimulationModeErase");
                            Assert.True(modeLine.IsVisible);
                            Assert.True(modeNew.Opacity > modeErase.Opacity);
                            Assert.Equal(SharedStrings.SimulationModeNew, AutomationProperties.GetItemStatus(simulate));
                            var jokerBars = (GradeChartView)marksView.FindName("JokerBars");
                            var jokerPanel = (MarkJokerView)marksView.FindName("JokerPanel");
                            Assert.False(jokerBars.IsVisible);
                            simulate.IsChecked = false;
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            Assert.True(simulate.IsChecked);
                            Assert.True(marksVm.ShowSimulation);
                            Assert.True(marksVm.ShowJoker);
                            Assert.False(marksVm.HasSimulation);
                            Assert.True(marksVm.HasJoker);
                            Assert.True(modeErase.Opacity > modeNew.Opacity);
                            Assert.Equal(SharedStrings.SimulationModeErase, AutomationProperties.GetItemStatus(simulate));
                            Assert.False(simulationBars.IsVisible);
                            Assert.False(simulationPanel.IsVisible);
                            Assert.True(jokerBars.IsVisible);
                            Assert.True(jokerPanel.IsVisible);
                            Assert.Same(marksVm.Joker, jokerPanel.DataContext);
                            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)marksView.FindName("SubjectAssessments")).Visibility);
                            Assert.Equal(marksVm.SelectedSubject!.Subject.Marks.Count, jokerBars.Grades!.Items.Count);
                            var erasable = jokerBars.Grades.Items.First(item => marksVm.Joker!.CanErase(item.Mark.Id)).Mark.Id;
                            Assert.False(marksVm.ToggleJokerCommand.CanExecute("missing"));
                            Assert.True(marksVm.ToggleJokerCommand.CanExecute(erasable));
                            marksVm.ToggleJokerCommand.Execute(erasable);
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            Assert.Equal(erasable, marksVm.Joker!.ErasedId);
                            Assert.True(jokerBars.Grades!.Items.Single(item => item.Mark.Id == erasable).Excluded);
                            Assert.Equal(marksVm.Joker.ResultAverageText, ((System.Windows.Documents.Run)jokerPanel.FindName("JokerAverage")).Text);
                            Assert.True(((FrameworkElement)jokerPanel.FindName("JokerErased")).IsVisible);
                            var jokerReset = (Button)jokerPanel.FindName("JokerReset");
                            Assert.True(jokerReset.IsEnabled);
                            jokerReset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            Assert.Null(marksVm.Joker.ErasedId);
                            simulate.IsChecked = false;
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            Assert.False(simulate.IsChecked);
                            Assert.False(marksVm.ShowSimulation);
                            Assert.False(marksVm.HasJoker);
                            Assert.False(jokerBars.IsVisible);
                            Assert.False(modeLine.IsVisible);
                            marksVm.ShowSimulation = true;
                            Assert.True(marksVm.ShowAddSimulation);
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            grade1.IsChecked = true;
                            marksVm.ShowBars = true;
                            Assert.False(marksVm.HasSimulation);
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            Assert.Equal(Visibility.Visible, ((FrameworkElement)marksView.FindName("SubjectAssessments")).Visibility);
                            Assert.Equal(unreadBeforeOverview, marksVm.NewCount);
                            marksVm.ShowSimulation = true;
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            Assert.Null(marksVm.Simulation!.Grade);
                            Assert.Null(marksVm.Simulation.Result);
                            Assert.False(grade1.IsChecked);
                            var ineligible = marksVm.OverviewSubjects.First(entry => !entry.CanSimulate);
                            marksVm.SelectedEntry = ineligible;
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            Assert.False(marksVm.HasSimulation);
                            Assert.True(marksVm.SimulationUnavailable);
                            Assert.False(simulationBars.IsVisible);
                            Assert.False(simulationPanel.IsVisible);
                            var unavailable = (TextBlock)marksView.FindName("SimulationUnavailableText");
                            Assert.True(unavailable.IsVisible);
                            Assert.Equal(MarkSimulation.UnavailableReason(ineligible), unavailable.Text);
                            Assert.Equal(unavailable.Text, (string)simulate.ToolTip);
                            marksVm.ShowGraph = true;
                            marksVm.SelectedEntry = preservedRows.Last();
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            var listScroll = Within<ScrollViewer>(marksList).First();
                            Assert.True(listScroll.ScrollableHeight > 0);
                            listScroll.ScrollToVerticalOffset(listScroll.ScrollableHeight);
                            main.UpdateLayout();
                            var offset = listScroll.VerticalOffset;
                            var links = (ItemsControl)marksView.FindName("ChildOverviewLinks");
                            var summary = Within<Button>(links).Single();
                            Assert.True(summary.Focus());
                            Assert.True(summary.IsKeyboardFocused);
                            var summaryPeer = new ButtonAutomationPeer(summary);
                            Assert.Contains(SharedStrings.MarksShowOverview, summaryPeer.GetName());
                            ((IInvokeProvider)summaryPeer.GetPattern(PatternInterface.Invoke)).Invoke();
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            Assert.False(marksVm.HasSubject);
                            Assert.Equal(listScroll.VerticalOffset, offset);
                            Assert.Same(preservedRows, marksVm.Entries);
                            Assert.Equal(unreadBeforeOverview, marksVm.NewCount);
                            Assert.True(marksVm.ShowGraph);
                            Assert.Equal(SharedStrings.MarksChildOverview.Replace("{0}", marksVm.ChildOverviews.Single().Label),
                                ((TextBlock)marksView.FindName("OverviewHeading")).Text);
                            var overviewCharts = (ItemsControl)marksView.FindName("ChildWideCharts");
                            var childChart = Assert.Single(marksVm.OverviewCharts);
                            Assert.Equal(childChart.Title, ((TextBlock)marksView.FindName("OverviewHeading")).Text);
                            Assert.Equal(Visibility.Collapsed, Within<TextBlock>(overviewCharts)
                                .Single(text => text.Name == "ChildOverviewTitle").Visibility);
                            Assert.DoesNotContain(Within<TextBlock>(overviewCharts),
                                text => childChart.HistoryValueLabel.Length > 0 && text.Text == childChart.HistoryValueLabel);
                            var coverageText = Within<TextBlock>(overviewCharts).Single(text => text.Name == "OverviewCoverage");
                            Assert.Equal(childChart.Coverage, coverageText.Text);
                            Assert.DoesNotContain(Within<TextBlock>(overviewCharts), text => text.Name == "OverviewPeriod");
                            Assert.DoesNotContain(Within<TextBlock>(overviewCharts), text => text.Text == childChart.Period);
                            foreach (var grade in marksVm.OverviewOverall)
                                Assert.Contains(Within<TextBlock>((ScrollViewer)marksView.FindName("OverviewHeaderScroll")),
                                    text => text.Text == grade.Text);
                            var overviewGraph = Within<GradeChartView>(overviewCharts).Single(chart => chart.Mode == GradeChartMode.History);
                            Assert.Same(childChart.History, overviewGraph.History);
                            Assert.Same(childChart.Bars, Within<GradeChartView>(overviewCharts)
                                .Single(chart => chart.Mode == GradeChartMode.Timeline).Grades);
                            var averageSelectors = Within<CheckBox>(marksView)
                                .Where(box => box.Name == "SemesterEndCheckBox").ToArray();
                            Assert.Single(averageSelectors);
                            Assert.All(averageSelectors, box => Assert.False(box.IsChecked));
                            Assert.DoesNotContain(Within<CheckBox>((Grid)marksView.FindName("OverviewPane")),
                                box => box.Name == "SemesterEndCheckBox");
                            var semesterEnd = averageSelectors.Single();
                            var rowHeights = RowContainers(marksList).ToDictionary(row => row, row => row.ActualHeight);
                            var overviewRows = Within<Button>((ScrollViewer)marksView.FindName("OverviewSubjectsScroll"))
                                .ToDictionary(row => row, row => row.ActualHeight);
                            semesterEnd.IsChecked = true;
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            Assert.True(marksVm.RoundSubjectAverages);
                            Assert.All(averageSelectors, box => Assert.True(box.IsChecked));
                            foreach (var (row, height) in rowHeights) Assert.Equal(height, row.ActualHeight);
                            foreach (var (row, height) in overviewRows) Assert.Equal(height, row.ActualHeight);
                            Assert.All(marksVm.OverviewOverall.Where(grade => grade.Average is not null),
                                grade => Assert.True(grade.SemesterEndEstimate));
                            Assert.True(main.ViewModel.Theme.RoundSubjectAverages);
                            var rowValues = Within<TextBlock>(marksList)
                                .Where(text => text.Name == "RoundedSubjectMark").ToArray();
                            Assert.NotEmpty(rowValues);
                            foreach (var roundedValue in rowValues)
                            {
                                var entry = (MarksEntry)roundedValue.DataContext;
                                Assert.Equal(entry.CanShowRoundedValue ? Visibility.Visible : Visibility.Collapsed,
                                    roundedValue.Visibility);
                                if (!entry.CanShowRoundedValue) continue;
                                var valuePair = (StackPanel)roundedValue.Parent;
                                var currentValue = Within<TextBlock>(valuePair).Single(text => text.Name == "CurrentSubjectAverage");
                                Assert.Equal(entry.RoundedValue, roundedValue.Text);
                                Assert.Same(application.Resources["Grade" + entry.RoundedValue], roundedValue.Foreground);
                                Assert.Equal(entry.Value, currentValue.Text);
                                var scale = Assert.IsType<ScaleTransform>(roundedValue.RenderTransform);
                                Assert.True(roundedValue.FontSize * scale.ScaleY > 1.5 * (double)application.Resources["ListSubjectSize"]);
                                Assert.True(currentValue.FontSize < (double)application.Resources["ListSubjectSize"]);
                                Assert.Equal(application.Resources["TextSecondary"], currentValue.Foreground);
                                Assert.True(roundedValue.TranslatePoint(new Point(), valuePair).X <
                                    currentValue.TranslatePoint(new Point(), valuePair).X);
                            }
                            Assert.Contains(Within<TextBlock>((ScrollViewer)marksView.FindName("OverviewSubjectsScroll")),
                                text => text.Name == "RoundedSubjectMark" && text.Visibility == Visibility.Visible);
                            Assert.Same(preservedRows, marksVm.Entries);
                            Assert.Same(childChart.History, Assert.Single(marksVm.OverviewCharts).History);
                            Assert.Equal(unreadBeforeOverview, marksVm.NewCount);
                            Assert.Equal("2", marksVm.Search);
                            semesterEnd.IsChecked = false;
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            Assert.All(averageSelectors, box => Assert.False(box.IsChecked));
                            foreach (var (row, height) in rowHeights) Assert.Equal(height, row.ActualHeight);
                            foreach (var (row, height) in overviewRows) Assert.Equal(height, row.ActualHeight);
                            Assert.All(rowValues, text => Assert.Equal(Visibility.Collapsed, text.Visibility));
                            var overviewScroll = (ScrollViewer)marksView.FindName("OverviewSubjectsScroll");
                            Assert.DoesNotContain(overviewGraph, Within<GradeChartView>(overviewScroll));
                            Assert.Equal(GradeChart.HistoryHeight, overviewGraph.ActualHeight);
                            var chartPosition = overviewGraph.TranslatePoint(new Point(), marksView);
                            overviewScroll.ScrollToEnd();
                            main.UpdateLayout();
                            Assert.Equal(chartPosition, overviewGraph.TranslatePoint(new Point(), marksView));
                            marksVm.SelectedEntry = preservedRows.Last();
                            main.UpdateLayout();
                            var navigation = (ListBox)main.FindName("FolderList");
                            var marksLink = Within<Button>(navigation).Single(button => button.IsVisible &&
                                button.Command == main.ViewModel.ShowMarksOverviewCommand);
                            Assert.True(marksLink.Focus());
                            var marksPeer = new ButtonAutomationPeer(marksLink);
                            Assert.Equal(SharedStrings.MarksTitle, marksPeer.GetName());
                            ((IInvokeProvider)marksPeer.GetPattern(PatternInterface.Invoke)).Invoke();
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            Assert.Null(marksVm.OverviewAccount);
                            Assert.False(marksVm.HasSubject);
                            Assert.Equal(offset, listScroll.VerticalOffset);
                            Assert.Equal("2", marksVm.Search);
                            Assert.True(marksVm.ShowGraph);
                            marksVm.SelectedEntry = preservedRows.Last();
                            main.UpdateLayout();
                            var titleLink = (Button)marksView.FindName("MarksTitleLink");
                            Assert.True(titleLink.Focus());
                            Assert.True(titleLink.IsKeyboardFocused);
                            var titlePeer = new ButtonAutomationPeer(titleLink);
                            Assert.Equal(SharedStrings.MarksTitle, titlePeer.GetName());
                            Assert.Equal(SharedStrings.MarksShowOverview, titlePeer.GetHelpText());
                            Assert.Contains((TextBlock)marksView.FindName("MarksTitleText"), Within<TextBlock>(titleLink));
                            ((IInvokeProvider)titlePeer.GetPattern(PatternInterface.Invoke)).Invoke();
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            Assert.Null(marksVm.OverviewAccount);
                            Assert.False(marksVm.HasSubject);
                            Assert.Equal(offset, listScroll.VerticalOffset);
                            Assert.Same(preservedRows, marksVm.Entries);
                            Assert.Equal(unreadBeforeOverview, marksVm.NewCount);
                            Assert.Equal("2", marksVm.Search);
                            Assert.True(marksVm.ShowGraph);
                        }
                        marksView.Height = double.NaN;
                        marksVm.Search = "";
                        marksVm.PropertyChanged += (_, _) => Assert.False(marksVm.ShowBars && marksVm.ShowGraph);
                        var originalWidth = main.Width;
                        foreach (var mode in new[] { "Light", "Dark" })
                        {
                            marksVm.ShowBars = false;
                            marksVm.ShowGraph = false;
                            main.ViewModel.Theme.Apply(mode);
                            AssertHistoryColors(main);
                            main.Width = mode == "Light" ? 880 : originalWidth;
                            marksVm.IsRecent = false;
                            marksVm.SelectedEntry = marksVm.Entries.Single(entry => entry.Subject.Subject.Id == "math-history");
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            Assert.False(barsChart.IsVisible);
                            Assert.False(historyChart.IsVisible);
                            Assert.False(barsToggle.IsChecked);
                            Assert.False(graphToggle.IsChecked);
                            var hiddenViewport = assessmentsScroll.ViewportHeight;
                            Assert.True(barsToggle.Focus());
                            Assert.True(barsToggle.IsKeyboardFocused);
                            var barsPeer = new ToggleButtonAutomationPeer(barsToggle);
                            var graphPeer = new ToggleButtonAutomationPeer(graphToggle);
                            ((IToggleProvider)barsPeer.GetPattern(PatternInterface.Toggle)).Toggle();
                            main.UpdateLayout();
                            Assert.True(barsChart.IsVisible);
                            Assert.False(historyChart.IsVisible);
                            Assert.True(barsToggle.IsChecked);
                            Assert.True(assessmentsScroll.ViewportHeight < hiddenViewport);
                            Assert.True(assessmentsScroll.ScrollableHeight > 0);
                            Assert.Equal(GradeChart.TimelineHeight, barsChart.ActualHeight);
                            var barsViewport = assessmentsScroll.ViewportHeight;
                            var barsPosition = barsChart.TranslatePoint(new Point(), marksView);
                            assessmentsScroll.ScrollToEnd();
                            main.UpdateLayout();
                            Assert.True(assessmentsScroll.VerticalOffset > 0);
                            Assert.Equal(barsPosition, barsChart.TranslatePoint(new Point(), marksView));
                            ((IToggleProvider)graphPeer.GetPattern(PatternInterface.Toggle)).Toggle();
                            main.UpdateLayout();
                            Assert.False(barsChart.IsVisible);
                            Assert.True(historyChart.IsVisible);
                            Assert.False(barsToggle.IsChecked);
                            Assert.True(graphToggle.IsChecked);
                            Assert.Equal(GradeChart.HistoryHeight, historyChart.ActualHeight);
                            Assert.Equal(barsViewport, assessmentsScroll.ViewportHeight, precision: 1);
                            var historyPosition = historyChart.TranslatePoint(new Point(), marksView);
                            assessmentsScroll.ScrollToTop();
                            main.UpdateLayout();
                            Assert.Equal(historyPosition, historyChart.TranslatePoint(new Point(), marksView));
                            Assert.True(assessmentsScroll.TranslatePoint(new Point(), marksView).Y >=
                                historyPosition.Y + historyChart.ActualHeight);
                            Assert.True(historyChart.ActualWidth > 92);
                            Assert.True(marksVm.History!.Available);
                            Assert.Equal(3, marksVm.History.Points.Count);
                            Assert.Equal(marksVm.History.AccessibleName,
                                UIElementAutomationPeer.CreatePeerForElement(historyChart).GetName());
                            var historyInfo = (Button)marksView.FindName("HistoryInfo");
                            Assert.Equal(marksVm.History.Explanation, new ButtonAutomationPeer(historyInfo).GetHelpText());
                            Assert.DoesNotContain(Within<TextBlock>(marksView), text => text.IsVisible && text.Text == marksVm.History.Explanation);
                            Assert.True(historyInfo.Focus());
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            var tooltip = Assert.IsType<ToolTip>(historyInfo.ToolTip);
                            Assert.True(tooltip.IsOpen);
                            Assert.Equal(marksVm.History.Explanation, Assert.IsType<TextBlock>(tooltip.Content).Text);
                            historyInfo.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                                PresentationSource.FromVisual(historyInfo), 0, System.Windows.Input.Key.Escape)
                                { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
                            Assert.False(tooltip.IsOpen);
                            ((IInvokeProvider)new ButtonAutomationPeer(historyInfo).GetPattern(PatternInterface.Invoke)).Invoke();
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            Assert.True(tooltip.IsOpen);
                            Assert.True(graphToggle.Focus());
                            Assert.False(tooltip.IsOpen);
                            Assert.True(Contrast(((SolidColorBrush)graphToggle.Foreground).Color,
                                ((SolidColorBrush)graphToggle.Background).Color) >= 4.5);
                            ((IToggleProvider)graphPeer.GetPattern(PatternInterface.Toggle)).Toggle();
                            main.UpdateLayout();
                            Assert.False(historyChart.IsVisible);
                            ((IToggleProvider)barsPeer.GetPattern(PatternInterface.Toggle)).Toggle();
                            await marksVm.OpenAsync(marksVm.SelectedSubject!.Assessments[0]);
                            Assert.True(marksVm.ShowBars);
                            var readerState = main.ViewModel.CaptureState();
                            await main.ViewModel.RestoreStateAsync(readerState);
                            Assert.True(marksVm.ShowBars);
                            Assert.False(marksVm.ShowGraph);
                            marksVm.SelectedEntry = marksVm.Entries.Single(entry => entry.Subject.Subject.Id == "math");
                            main.UpdateLayout();
                            Assert.True(marksVm.ShowBars);
                            Assert.False(marksVm.ShowGraph);
                            ((IToggleProvider)graphPeer.GetPattern(PatternInterface.Toggle)).Toggle();
                            main.UpdateLayout();
                            Assert.True(marksVm.ShowGraph);
                            Assert.True(historyChart.IsVisible);
                            Assert.Equal(1, marksVm.History!.OmittedCount);
                            Assert.DoesNotContain(Within<TextBlock>(marksView), text => text.IsVisible &&
                                (text.Text == marksVm.History.Brief || text.Text == SharedStrings.MarksHistoryTitle));
                            Assert.Equal(marksVm.History.Explanation, new ButtonAutomationPeer(historyInfo).GetHelpText());
                            marksVm.SelectedEntry = marksVm.Entries.Single(entry => entry.Subject.Subject.Id == "english");
                            main.UpdateLayout();
                            Assert.True(historyChart.IsVisible);
                            Assert.True(historyChart.History!.IsPercent);
                            Assert.Equal(85m, Assert.Single(historyChart.History.Points).Average);
                            Assert.Equal(historyChart.History.Explanation, new ButtonAutomationPeer(historyInfo).GetHelpText());
                            ((IToggleProvider)barsPeer.GetPattern(PatternInterface.Toggle)).Toggle();
                            main.UpdateLayout();
                            Assert.True(barsChart.IsVisible);
                            Assert.True(marksVm.HasBars);
                            Assert.False(marksVm.BarsUnavailable);
                            Assert.Null(barsChart.Grades);
                            Assert.Equal(85m, Assert.Single(barsChart.Percentages!.Items).Percent);
                            Assert.Equal(barsChart.Percentages.AccessibleName,
                                UIElementAutomationPeer.CreatePeerForElement(barsChart).GetName());
                            Assert.Equal(GradeChart.TimelineHeight, barsChart.ActualHeight);
                            await marksVm.OpenAsync(marksVm.SelectedSubject!.Assessments[0]);
                            main.UpdateLayout();
                            Assert.Equal("points", barsChart.SelectedId);
                            Assert.True(marksVm.ShowBars);
                            ((IToggleProvider)graphPeer.GetPattern(PatternInterface.Toggle)).Toggle();
                            marksVm.SelectedEntry = marksVm.Entries.Single(entry => entry.Subject.Subject.Id == "science");
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            main.UpdateLayout();
                            Assert.True(marksVm.ShowGraph);
                            Assert.False(historyChart.IsVisible);
                            Assert.True(barsToggle.IsEnabled);
                            Assert.True(graphToggle.IsEnabled);
                            ((IToggleProvider)barsPeer.GetPattern(PatternInterface.Toggle)).Toggle();
                            main.UpdateLayout();
                            Assert.True(marksVm.BarsUnavailable);
                            Assert.Contains(Within<TextBlock>(marksView), text => text.IsVisible && text.Text == SharedStrings.MarksBarsUnavailable);
                            await main.ViewModel.SelectAllChildrenAsync();
                            marksVm.SelectedEntry = marksVm.Entries.First(entry => entry.Subject.Subject.Id == "math-history");
                            main.UpdateLayout();
                            Assert.True(marksVm.ShowBars);
                            ((IToggleProvider)graphPeer.GetPattern(PatternInterface.Toggle)).Toggle();
                            var child = main.ViewModel.Accounts.First(account => account.Login.Username != marksVm.SelectedSubject!.Owner.Username);
                            await main.ViewModel.SelectAccountAsync(child);
                            marksVm.SelectedEntry = marksVm.Entries.Single(entry => entry.Subject.Subject.Id == "math-history");
                            main.UpdateLayout();
                            Assert.True(marksVm.ShowGraph);
                            Assert.True(historyChart.IsVisible);
                        }
                        main.Width = originalWidth;
                        await main.ViewModel.SelectAllChildrenAsync();
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        main.UpdateLayout();
                        Assert.Contains(RowContainers(marksList).SelectMany(Within<Border>), avatar => avatar.Width == 24 && avatar.IsVisible);
                        await main.ViewModel.SelectAccountAsync(main.ViewModel.Accounts.Single(account => account.Login.Username == "reader-shades"));
                        main.ViewModel.SelectedFolder = main.ViewModel.Navigation.Single(folder => folder.Key == "received");
                        await main.ViewModel.FolderReady;
                        main.ViewModel.SelectedMessage = main.ViewModel.Messages.Single(row => row.Message.Id == "original");
                        await main.ViewModel.MessageReady;
                        await main.ViewModel.Theme.SetListDensityAsync(previousDensity);
                        await main.ViewModel.Theme.SetReadingSizeAsync(previousReadingSize);
                        main.Width = 880;
                        main.Height = 620;
                        await main.ViewModel.Theme.SetReadingSizeAsync("Large");
                        main.UpdateLayout();
                        await AssertHelpMenuAsync();
                        Assert.Equal(header.ActualWidth, band.ActualWidth);
                        Assert.True(band.ActualHeight > 0);
                        main.ViewModel.OpenRelatedCommand.Execute(Assert.Single(main.ViewModel.Related));
                        await main.ViewModel.FolderReady;
                        await main.ViewModel.MessageReady;
                        Assert.Equal("sent", main.ViewModel.SelectedFolder!.Key);
                        Assert.Equal("reply", main.ViewModel.SelectedMessage!.Message.Id);
                        main.ViewModel.SelectedFolder = main.ViewModel.Navigation.Single(folder => folder.Key == "received");
                        await main.ViewModel.FolderReady;
                        main.ViewModel.SelectedMessage = main.ViewModel.Messages.Single(row => row.Message.Id == "unrelated");
                        await main.ViewModel.MessageReady;
                        main.UpdateLayout();
                        Assert.False(main.ViewModel.HasRelated);
                        Assert.Equal(Visibility.Collapsed, band.Visibility);
                        Assert.Equal(0, band.ActualHeight);
                        Assert.Equal(Visibility.Collapsed, attachmentBand.Visibility);
                        Assert.Equal(0, attachmentBand.ActualHeight);
                        await main.ViewModel.Theme.SetReadingSizeAsync("Medium");
                        main.Width = 1000;
                        main.Height = 700;

                        await main.ViewModel.ActivateAccountAsync("https://school.example", "test");
                        main.ViewModel.SelectedFolder = main.ViewModel.Navigation.Single(folder => folder.Key == "sent");
                        await main.ViewModel.FolderReady;
                        main.ViewModel.SearchText = "sent Sep";
                        main.ViewModel.Sort = MessageSort.Sender;
                        main.ViewModel.Grouping = ListGrouping.Sender;
                        await main.ViewModel.FolderReady;
                        main.ViewModel.SelectedMessage = main.ViewModel.Messages.Single(row => row.Message.Id == "sent-old");
                        await main.ViewModel.MessageReady;
                        var updates = main.Updates;
                        var appearance = main.ViewModel.Theme;
                        var wasDark = appearance.IsDark;
                        async Task<MainWindow> ClickLanguageAsync(MainWindow current)
                        {
                            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            var button = (Button)current.FindName("LanguageButton");
                            Assert.True(button.IsEnabled, "The language button must be enabled after loading.");
                            var invoke = (IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke);
                            invoke.Invoke();
                            for (var attempt = 0; attempt < 500; attempt++)
                            {
                                if (application.MainWindow is MainWindow next && next != current)
                                {
                                    await next.InitializeAsync();
                                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                                    Assert.True(((Button)next.FindName("LanguageButton")).IsEnabled,
                                        "The rebuilt window must allow the next language switch.");
                                    Assert.Equal(0, DwmGetWindowAttribute(new WindowInteropHelper(next).Handle, 14, out var cloaked, sizeof(int)));
                                    Assert.True(cloaked == 0, "The rebuilt window must be revealed after rendering.");
                                    Assert.False(current.IsVisible, "The previous window must close only after the replacement is revealed.");
                                    await AssertTitleBarRefreshAsync(next);
                                    return next;
                                }
                                await Task.Delay(10);
                            }
                            throw new TimeoutException("The language button did not rebuild the window.");
                        }
                        LanguageSettings.Apply("en");
                        main.ViewModel.OpenSettingsCommand.Execute(null);
                        ((Expander)main.FindName("RefreshSection")).IsExpanded = true;
                        await appearance.SetAlwaysRefreshAllChildrenAsync(true);
                        await appearance.SetRefreshIntervalAsync(60);
                        foreach (var name in new[] { "Messages", "FolderList" })
                        {
                            var list = (ListBox)main.FindName(name);
                            list.IsEnabled = false;
                            list.UpdateLayout();
                            var chrome = (Border)VisualTreeHelper.GetChild(list, 0);
                            Assert.True(chrome.Background is SolidColorBrush { Color.A: 0 },
                                $"{name} must keep its themed surface while disabled during a language switch.");
                            list.IsEnabled = true;
                        }
                        main = await ClickLanguageAsync(main);
                        Assert.False(automaticTimer.IsEnabled, "The old window must not keep a duplicate refresh timer.");
                        var replacementTimer = (DispatcherTimer)typeof(MainWindow)
                            .GetField("automaticRefresh", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                            .GetValue(main)!;
                        Assert.True(replacementTimer.IsEnabled);
                        Assert.Equal(TimeSpan.FromHours(1), replacementTimer.Interval);
                        Assert.Equal(60, ((ComboBox)main.FindName("RefreshIntervalBox")).SelectedValue);
                        Assert.Equal("cs", LanguageSettings.Code);
                        Assert.Equal(Visibility.Collapsed, ((Expander)main.FindName("TranslationSection")).Visibility);
                        Assert.False(MessageDocument.GetShowTranslation((RichTextBox)main.FindName("ContentReader")));
                        Assert.Equal("CS", ((TextBlock)main.FindName("LanguageCodeText")).Text);
                        Assert.True(main.ViewModel.SettingsOpen);
                        Assert.True(((Expander)main.FindName("RefreshSection")).IsExpanded);
                        Assert.True(main.ViewModel.Theme.AlwaysRefreshAllChildren);
                        AssertRepositoryLink();
                        Assert.Equal("Odeslané", main.ViewModel.FolderTitle);
                        await AssertHelpMenuAsync();
                        Assert.Equal("test", main.Account!.Username);
                        Assert.Equal("sent Sep", main.ViewModel.SearchText);
                        Assert.Equal(MessageSort.Sender, main.ViewModel.Sort);
                        Assert.Equal(ListGrouping.Sender, main.ViewModel.Grouping);
                        Assert.Equal("sent-old", main.ViewModel.SelectedMessage!.Message.Id);
                        Assert.Same(updates, main.Updates);
                        Assert.Same(appearance, main.ViewModel.Theme);
                        Assert.Equal(wasDark, appearance.IsDark);
                        Assert.Equal("cs", await LanguageSettings.LoadAsync(Path.Combine(directory, "language.json"), "en-US"));
                        Assert.Equal("20. 11. 2026 14:09",
                            new DateTime(2026, 11, 20, 14, 9, 0).ToString(SharedStrings.DateLongFormat, LanguageSettings.Culture));
                        Assert.Equal("1,5 MB", AttachmentRow.FormatSize(1572864));
                        Assert.Equal("listopad 2025", MessageInsights.DateGroup(new DateTimeOffset(2025, 11, 1, 12, 0, 0, TimeSpan.Zero), new DateTime(2026, 11, 22)));
                        main = await ClickLanguageAsync(main);
                        Assert.Equal("uk", LanguageSettings.Code);
                        Assert.Equal(Visibility.Visible, ((Expander)main.FindName("TranslationSection")).Visibility);
                        Assert.True(MessageDocument.GetShowTranslation((RichTextBox)main.FindName("ContentReader")));
                        Assert.Equal("UK", ((TextBlock)main.FindName("LanguageCodeText")).Text);
                        AssertRepositoryLink();
                        await AssertHelpMenuAsync();
                        Assert.Equal("sent-old", main.ViewModel.SelectedMessage!.Message.Id);
                        Assert.Equal("20 листопада 2026 р. 14:09",
                            new DateTime(2026, 11, 20, 14, 9, 0).ToString(SharedStrings.DateLongFormat, LanguageSettings.Culture));
                        Assert.Equal("1,5 МБ", AttachmentRow.FormatSize(1572864));
                        main = await ClickLanguageAsync(main);
                        Assert.Equal("de", LanguageSettings.Code);
                        Assert.Equal("DE", ((TextBlock)main.FindName("LanguageCodeText")).Text);
                        AssertRepositoryLink();
                        await AssertHelpMenuAsync();
                        Assert.Equal("sent-old", main.ViewModel.SelectedMessage!.Message.Id);
                        Assert.Equal("20. November 2026 14:09",
                            new DateTime(2026, 11, 20, 14, 9, 0).ToString(SharedStrings.DateLongFormat, LanguageSettings.Culture));
                        Assert.Equal("1,5 MB", AttachmentRow.FormatSize(1572864));
                        main = await ClickLanguageAsync(main);
                        Assert.Equal("en", LanguageSettings.Code);
                        AssertRepositoryLink();
                        Assert.Equal("Sent", main.ViewModel.FolderTitle);
                        Assert.Equal("sent-old", main.ViewModel.SelectedMessage!.Message.Id);
                        Assert.Equal("1.5 MB", AttachmentRow.FormatSize(1572864));
                    }
                    finally
                    {
                        var closingTimer = (DispatcherTimer)typeof(MainWindow)
                            .GetField("automaticRefresh", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                            .GetValue(main)!;
                        main.Close();
                        Assert.False(closingTimer.IsEnabled);
                    }
                    completion.SetResult();
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine(error);
                    completion.SetException(error);
                }
                finally
                {
                    SharedStrings.Culture = null;
                    OBK.App.Localization.AppStrings.Culture = null;
                    CultureInfo.CurrentCulture = originalCulture;
                    CultureInfo.CurrentUICulture = originalUiCulture;
                    CultureInfo.DefaultThreadCurrentCulture = originalDefault;
                    CultureInfo.DefaultThreadCurrentUICulture = originalDefaultUi;
                    if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
                    application.Shutdown();
                }
            }));
            application.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(60));
        thread.Join();
    }

    private static void AssertHistoryColors(FrameworkElement host)
    {
        foreach (var width in new[] { 220, 600 })
        foreach (var values in new decimal[][] { [1, 5], [5, 1], [1.25m, 1.75m], [2.5m, 2.5m], [1], [5] })
        foreach (var percent in new[] { false, true })
        {
            var history = new GradeHistory(values.Select((value, index) =>
                new GradeHistoryPoint(new DateTime(2026, 11, 2 + index * 10), percent ? 100 - (value - 1) * 25 : value)).ToArray(),
                GradeHistoryUnavailable.None) { IsPercent = percent };
            var chart = new GradeChartView { Mode = GradeChartMode.History, History = history };
            for (var grade = 1; grade <= 5; grade++)
                chart.Resources["Grade" + grade] = host.FindResource("Grade" + grade);
            chart.Measure(new Size(width, GradeChart.HistoryHeight));
            chart.Arrange(new Rect(0, 0, width, GradeChart.HistoryHeight));
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(width, (int)GradeChart.HistoryHeight,
                96, 96, PixelFormats.Pbgra32);
            bitmap.Render(chart);
            var pixels = new byte[width * (int)GradeChart.HistoryHeight * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);
            void AssertColor(double x, double y, decimal value)
            {
                var (grade, fraction) = GradeChart.ColorBlend(value);
                var a = ((SolidColorBrush)host.FindResource("Grade" + grade)).Color;
                var b = ((SolidColorBrush)host.FindResource("Grade" + (grade + 1))).Color;
                var offset = ((int)y * width + (int)x) * 4;
                Assert.Equal(255, pixels[offset + 3]);
                foreach (var (actual, first, second) in new[]
                {
                    (pixels[offset], a.B, b.B), (pixels[offset + 1], a.G, b.G), (pixels[offset + 2], a.R, b.R)
                })
                    Assert.InRange(Math.Abs(actual - (first + (second - first) * fraction)), 0, 5);
            }
            var layout = GradeChart.History(history, width);
            foreach (var dot in layout.Shapes.Where(shape => shape.Ink == ChartInk.GradeValue))
                AssertColor(dot.X + 3, dot.Y + 3, dot.GradeValue);
            foreach (var line in layout.Shapes.Where(shape => shape.Ink == ChartInk.Gradient))
            {
                foreach (var fraction in new[] { 0.25, 0.5, 0.75 })
                {
                    var y = line.Y + line.Height * fraction;
                    // Sample at the pixel center, since the brush is mapped to drawing coordinates.
                    var value = 1 + (decimal)(((int)y + 0.5 - line.GradientTop) / line.GradientHeight * 4);
                    AssertColor(line.X + line.Width * fraction, y, value);
                }
            }
        }
    }

    private static double Contrast(Color foreground, Color background)
    {
        static double Luminance(Color color)
        {
            static double Linear(byte value)
            {
                var channel = value / 255.0;
                return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        }
        var first = Luminance(foreground);
        var second = Luminance(background);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowRgn(IntPtr hwnd, IntPtr region);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr handle);
}
