using OBK.App;
using OBK.Core;
using OBK.Core.Localization;
using OBK.Verification;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Storage.Streams;
using Xunit;

namespace OBK.Tests;

public sealed class PdfPreviewTests
{
    [Theory]
    [InlineData("Document.PDF", true)]
    [InlineData("Document.pdf.exe", false)]
    [InlineData("Document.docx", false)]
    public void OnlyPdfFilenamesAreEligible(string name, bool expected) =>
        Assert.Equal(expected, PdfPreview.Supports(name));

    [Fact]
    public void FullDocumentUsesVariablePageGeometryAndOnlyReturnsViewportPages()
    {
        var sizes = Enumerable.Range(0, 1000).Select(i => new PdfPageSize(i % 2 == 0 ? 300 : 400, i % 2 == 0 ? 400 : 300)).ToArray();
        var first = new PdfPreviewLayout(sizes, PdfDisplayMode.FirstPage, 300);
        Assert.Equal(1, first.Count);
        Assert.Equal([0], first.VisiblePages(0, 200));
        Assert.Empty(first.VisiblePages(first.Height, first.Height + 200));
        var full = new PdfPreviewLayout(sizes, PdfDisplayMode.FullDocument, 300);
        Assert.Equal([500], full.VisiblePages(full.Top(500) + 1, full.Top(501) - 1));
        Assert.Equal([0, 1], full.VisiblePages(0, full.Top(1) + 1));
        Assert.Equal([999], full.VisiblePages(full.Top(999), full.Height + 100));
        Assert.Equal(225, full.PageHeight(1));
        Assert.Throws<ObkException>(() => new PdfPreviewLayout([new(double.NaN, 1)], PdfDisplayMode.FirstPage, 300));
        Assert.Throws<ObkException>(() => new PdfPreviewLayout([new(1, 0)], PdfDisplayMode.FirstPage, 300));
        Assert.Throws<ObkException>(() => new PdfPreviewLayout([new(1, 1e9)], PdfDisplayMode.FirstPage, 300));
        Assert.Throws<ObkException>(() => new PdfPreviewLayout(sizes, (PdfDisplayMode)12, 300));
        Assert.Throws<ObkException>(() => new PdfPreviewLayout(new PdfPageSize[10_001], PdfDisplayMode.FullDocument, 300));
    }

    [Fact]
    public async Task CachedNativePdfPagesRenderWithoutExportAndRejectBadOrProtectedInput()
    {
        var directory = Path.Combine(Path.GetTempPath(), "obk-pdf-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new LocalStore(Path.Combine(directory, "cache.sqlite3"));
            var account = new Login("https://pdf.example", "fictional");
            var file = new Attachment { Id = "pdf", Name = "Fictional.PDF" };
            await store.SaveAttachmentAsync(account.Url, account.Username, file, new MemoryStream(PdfFixture.Create()));
            var files = Directory.GetFiles(directory, "*", SearchOption.AllDirectories);
            var sizes = await PdfPreviewDecoder.DescribeAsync(store, account, file, CancellationToken.None);
            Assert.Equal(2, sizes.Length);
            Assert.True(sizes[0].Height > sizes[0].Width);
            Assert.True(sizes[1].Width > sizes[1].Height);
            var pages = await PdfPreviewDecoder.RenderAsync(store, account, file, [0, 1], 256, CancellationToken.None);
            Assert.Equal(2, pages.Count);
            foreach (var image in pages.Values)
            {
                Assert.True(image.IsFrozen);
                Assert.InRange(image.PixelWidth, 1, 256);
                Assert.InRange(image.PixelHeight, 1, 256);
            }
            Assert.Equal(files, Directory.GetFiles(directory, "*", SearchOption.AllDirectories));
            await Assert.ThrowsAsync<ObkException>(() => PdfPreviewDecoder.DescribeAsync(store,
                account with { Username = "other" }, file, CancellationToken.None));
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                PdfPreviewDecoder.RenderAsync(store, account, file, [0], 256, cancelled.Token));
            await store.SaveAttachmentAsync(account.Url, account.Username, file, new MemoryStream("not a PDF"u8.ToArray()));
            await Assert.ThrowsAsync<COMException>(() => PdfPreviewDecoder.DescribeAsync(store, account, file, CancellationToken.None));
            var encrypted = PdfFixture.Create(passwordProtected: true);
            await store.SaveAttachmentAsync(account.Url, account.Username, file, new MemoryStream(encrypted));
            await Assert.ThrowsAsync<COMException>(() => PdfPreviewDecoder.DescribeAsync(store, account, file, CancellationToken.None));
            using var input = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(input))
            {
                writer.WriteBytes(encrypted);
                await writer.StoreAsync();
                writer.DetachStream();
            }
            Assert.Equal(2u, (await PdfDocument.LoadFromStreamAsync(input, "sample")).PageCount);
            await store.SaveAttachmentAsync(account.Url, account.Username, file,
                new MemoryStream(new byte[AttachmentPreview.MaximumBytes + 1]));
            await Assert.ThrowsAsync<ObkException>(() => PdfPreviewDecoder.DescribeAsync(store, account, file, CancellationToken.None));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
    }

    internal static async Task VerifyWindowAsync(string directory)
    {
        var store = new LocalStore(Path.Combine(directory, "pdf", "cache.sqlite3"));
        var account = new Login("https://pdf.example", "fictional");
        var file = new Attachment { Id = "pdf", Name = "Fictional.PDF" };
        var pending = new Attachment { Id = "pending", Name = "Pending.pdf" };
        var folders = Folders.Empty();
        folders["received"].Add(new Message
        {
            Id = "pdf", Title = "Fictional PDF", Text = "<p>PDF pages belong below this message.</p>",
            SentDate = SchoolYear.Current().Start.ToString("O"), Attachments = [file, pending]
        });
        store.SaveArchive(account.Url, account.Username, SchoolYear.Current(), "Fictional school", folders);
        store.SaveAccount(account.Url, account.Username, "Sample", "Fictional school");
        await store.SaveAttachmentAsync(account.Url, account.Username, file, new MemoryStream(PdfFixture.Create(40)));
        var window = new MainWindow(store, showLogin: false, enableUpdates: false);
        try
        {
            window.Show();
            await window.InitializeAsync();
            var vm = window.ViewModel;
            await vm.FolderReady;
            await vm.MessageReady;
            window.UpdateLayout();
            var scroll = (ScrollViewer)window.FindName("ReadingScroll");
            var preview = Descendants(window).OfType<AttachmentPdfPreview>().First();
            var body = (RichTextBox)window.FindName("ContentReader");
            Assert.True(preview.TranslatePoint(new Point(), window).Y >= body.TranslatePoint(new Point(0, body.ActualHeight), window).Y);
            preview.BringIntoView();
            await WaitForAsync(() => Descendants(preview).OfType<Image>().Any(image => image.Source is not null));
            var actions = Descendants(preview).OfType<Button>().ToArray();
            Assert.Equal(2, actions.Length);
            Assert.Equal(actions, Descendants((StackPanel)preview.Parent).OfType<Button>().ToArray());
            Assert.Same(vm.OpenAttachmentCommand, actions[0].Command);
            Assert.Same(vm.SaveAttachmentCommand, actions[1].Command);
            Assert.All(actions, button => Assert.Same(vm.PdfAttachments[0], button.CommandParameter));
            var overlay = (Border)((WrapPanel)actions[0].Parent).Parent;
            Assert.Equal(0d, overlay.Opacity);
            Assert.True(actions[0].Focus());
            await WaitForAsync(() => overlay.Opacity == 1 && overlay.IsHitTestVisible);
            Assert.Equal(PdfDisplayMode.FirstPage, vm.Theme.PdfDisplayMode);
            Assert.Equal(SharedStrings.PdfPageNumber.Replace("{0}", "1").Replace("{1}", "40"),
                Assert.Single(preview.Children.OfType<TextBlock>()).Text);
            var firstHeight = preview.ActualHeight;
            await vm.Theme.SetPdfDisplayModeAsync(PdfDisplayMode.FullDocument);
            var restored = new ThemeManager(Path.Combine(directory, "pdf", "appearance.json"));
            await restored.InitializeAsync();
            Assert.Equal(PdfDisplayMode.FullDocument, restored.PdfDisplayMode);
            window.UpdateLayout();
            await WaitForAsync(() => preview.ActualHeight > firstHeight * 20);
            var localTop = preview.TranslatePoint(new Point(), scroll).Y + scroll.VerticalOffset;
            scroll.ScrollToVerticalOffset(localTop + preview.ActualHeight - scroll.ViewportHeight);
            window.UpdateLayout();
            await WaitForAsync(() => preview.Children.OfType<TextBlock>().Any(label =>
                label.Text == Localized.Format(SharedStrings.PdfPageNumber, 40, 40)) &&
                Descendants(preview).OfType<Image>().Any(image => image.Source is not null));
            Assert.Equal(2 * preview.Children.OfType<Border>().Count(), Descendants(preview).OfType<Button>().Count());
            Assert.InRange(preview.Children.Count, 2, 8);
            Assert.True(vm.OpenAttachmentCommand.CanExecute(vm.PdfAttachments[0]));
            Assert.False(vm.OpenAttachmentCommand.CanExecute(vm.PdfAttachments[1]));
            await vm.Theme.SetPdfDisplayModeAsync(PdfDisplayMode.FirstPage);
            window.UpdateLayout();
            preview.BringIntoView();
            await WaitForAsync(() => Math.Abs(preview.ActualHeight - firstHeight) < 1 &&
                Descendants(preview).OfType<Image>().Any(image => image.Source is not null));
            vm.SettingsOpen = true;
            await WaitForAsync(() => preview.Children.Count == 0);
            await restored.InitializeAsync();
            Assert.Equal(PdfDisplayMode.FirstPage, restored.PdfDisplayMode);
            await Assert.ThrowsAsync<ObkException>(() => restored.SetPdfDisplayModeAsync((PdfDisplayMode)99));
            vm.SettingsOpen = false;
            await store.SaveAttachmentAsync(account.Url, account.Username, pending, new MemoryStream(PdfFixture.Create()));
            vm.PdfAttachments[1].UpdateInfo(store.AttachmentInfo(account.Url, account.Username, pending.Id));
            var downloaded = Descendants(window).OfType<AttachmentPdfPreview>().Last();
            window.UpdateLayout();
            downloaded.BringIntoView();
            await WaitForAsync(() => Descendants(downloaded).OfType<Image>().Any(image => image.Source is not null),
                () => $"Cached={downloaded.Cached}, loaded={downloaded.IsLoaded}, visible={downloaded.IsVisible}, " +
                    $"size={downloaded.ActualWidth}x{downloaded.ActualHeight}, y={downloaded.TranslatePoint(new Point(), scroll).Y}, " +
                    $"viewport={scroll.ViewportHeight}, offset={scroll.VerticalOffset}, " +
                    $"text={string.Join("; ", downloaded.Children.OfType<TextBlock>().Select(label => label.Text))}");
            Assert.True(vm.OpenAttachmentCommand.CanExecute(vm.PdfAttachments[1]));
            vm.SelectedMessage = null;
            await vm.MessageReady;
            window.UpdateLayout();
            Assert.Empty(vm.PdfAttachments);
            await WaitForAsync(() => downloaded.Children.Count == 0);
        }
        finally { window.Close(); }
    }

    private static async Task WaitForAsync(Func<bool> condition, Func<string>? detail = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(20);
        Assert.True(condition(), detail?.Invoke() ?? "The inline PDF did not reach the expected viewport state.");
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, index);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
}
