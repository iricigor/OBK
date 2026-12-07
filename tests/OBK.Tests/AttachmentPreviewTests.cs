using OBK.App;
using OBK.Core;
using OBK.Core.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Xunit;

namespace OBK.Tests;

public sealed class AttachmentPreviewTests
{
    [Theory]
    [InlineData("photo.JPG", true)]
    [InlineData("photo.JpEg", true)]
    [InlineData("photo.png", true)]
    [InlineData("photo.gif", false)]
    [InlineData("photo.svg", false)]
    [InlineData("photo.jpg.exe", false)]
    public void OnlyJpegAndPngFilenamesAreEligible(string name, bool expected) =>
        Assert.Equal(expected, AttachmentPreview.Supports(name));

    [Theory]
    [InlineData(false, 3000, 1500, 128, 128, 64)]
    [InlineData(true, 1500, 3000, 128, 64, 128)]
    [InlineData(false, 40, 20, 128, 40, 20)]
    public void NativeDecoderBoundsPixelsAndDetachesFromInput(bool jpeg, int width, int height, int edge,
        int expectedWidth, int expectedHeight)
    {
        var image = AttachmentPreviewDecoder.Decode(ImageBytes(width, height, jpeg), edge);
        Assert.Equal(expectedWidth, image.PixelWidth);
        Assert.Equal(expectedHeight, image.PixelHeight);
        Assert.True(image.IsFrozen);
        var pixels = new byte[image.PixelHeight * image.PixelWidth * 4];
        image.CopyPixels(pixels, image.PixelWidth * 4, 0);
    }

    [Fact]
    public void NativeDecoderPreservesPngTransparencyAndRejectsRenamedNonImages()
    {
        var image = AttachmentPreviewDecoder.Decode(ImageBytes(2, 1, transparent: true), 128);
        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[8];
        converted.CopyPixels(pixels, 8, 0);
        Assert.Equal(0, pixels[3]);
        Assert.Throws<ObkException>(() => AttachmentPreviewDecoder.Decode("<svg/>"u8.ToArray(), 128));
        Assert.ThrowsAny<Exception>(() => AttachmentPreviewDecoder.Decode([255, 216, 255, 0], 128));
    }

    [Fact]
    public void DimensionAndPageBudgetsAreEnforcedBeforePixelAllocation()
    {
        Assert.Equal((2048, 1024), AttachmentPreview.DecodeSize(8000, 4000, 2048));
        Assert.Throws<ObkException>(() => AttachmentPreview.DecodeSize(8001, 4000, 2048));
        Assert.Throws<ObkException>(() => AttachmentPreview.DecodeSize(int.MaxValue, int.MaxValue, 128));
        Assert.Throws<ObkException>(() => AttachmentPreview.DecodeSize(0, 100, 128));
        foreach (var count in new[] { 1, 5, 50, 1000 })
        {
            var edge = AttachmentPreview.EdgeFor(count);
            Assert.InRange(edge, 1, 2048);
            Assert.True((long)edge * edge * count <= 8 * 1024 * 1024);
        }
    }

    internal static byte[] ImageBytes(int width, int height, bool jpeg = false, bool transparent = false)
    {
        var pixels = new byte[width * height * 4];
        for (var index = 0; index < pixels.Length; index += 4)
        {
            pixels[index] = 180;
            pixels[index + 1] = (byte)(index / 4 % width * 255 / width);
            pixels[index + 2] = 30;
            pixels[index + 3] = transparent && index == 0 ? (byte)0 : (byte)255;
        }
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        BitmapEncoder encoder = jpeg ? new JpegBitmapEncoder() : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    internal static async Task VerifyWindowAsync(string directory)
    {
        var store = new LocalStore(Path.Combine(directory, "preview", "cache.sqlite3"));
        var files = new[]
        {
            new Attachment { Id = "landscape", Name = "Landscape.PNG" },
            new Attachment { Id = "portrait", Name = "Portrait.jpg" },
            new Attachment { Id = "corrupt", Name = "Damaged.png" },
            new Attachment { Id = "pending", Name = "Pending.png" },
            new Attachment { Id = "document", Name = "Notes.txt" }
        };
        var folders = Folders.Empty();
        folders["received"].Add(new Message
        {
            Id = "previews", Title = "Fictional image attachments", Text = "<p>Images appear below this message.</p>",
            SentDate = SchoolYear.Current().Start.ToString("O"), Attachments = files.ToList()
        });
        store.SaveArchive("https://preview.example", "sample", SchoolYear.Current(), "Fictional school", folders);
        store.SaveAccount("https://preview.example", "sample", "Sample", "Fictional school");
        await store.SaveAttachmentAsync("https://preview.example", "sample", files[0], new MemoryStream(ImageBytes(3000, 1500)));
        await store.SaveAttachmentAsync("https://preview.example", "sample", files[1], new MemoryStream(ImageBytes(1500, 3000, jpeg: true)));
        await store.SaveAttachmentAsync("https://preview.example", "sample", files[2], new MemoryStream("not an image"u8.ToArray()));
        var window = new MainWindow(store, showLogin: false, enableUpdates: false);
        try
        {
            window.Show();
            await window.InitializeAsync();
            var vm = window.ViewModel;
            await vm.FolderReady;
            await vm.MessageReady;
            await vm.ImagePreviewsReady;
            Assert.Equal(3, vm.VisibleAttachments.Count);
            Assert.Equal(4, vm.ImageAttachments.Count);
            Assert.All(vm.ImageAttachments.Take(2), row => Assert.True(row.HasPreview));
            Assert.Equal(SharedStrings.AttachmentPreviewFailed, vm.ImageAttachments[2].PreviewStatus);
            Assert.True(vm.OpenAttachmentCommand.CanExecute(vm.ImageAttachments[2]));
            Assert.False(vm.ImageAttachments[3].HasPreview);
            Assert.False(vm.OpenAttachmentCommand.CanExecute(vm.ImageAttachments[3]));
            foreach (var theme in new[] { "Light", "Dark" })
            {
                await vm.Theme.SetAsync(theme);
                window.UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var images = Descendants(window).OfType<Image>().Where(image => image.DataContext is AttachmentRow).ToArray();
                Assert.Equal(2, images.Length);
                Assert.All(images.Take(2), image =>
                {
                    Assert.True(image.IsVisible);
                    Assert.InRange(image.ActualHeight, 1, 360);
                    Assert.True(image.ActualWidth <= ((FrameworkElement)image.Parent).ActualWidth);
                });
                var body = (RichTextBox)window.FindName("ContentReader");
                var band = (FrameworkElement)window.FindName("AttachmentBand");
                Assert.True(band.TranslatePoint(new Point(), window).Y < body.TranslatePoint(new Point(), window).Y);
                Assert.True(images[0].TranslatePoint(new Point(), window).Y > body.TranslatePoint(new Point(0, body.ActualHeight), window).Y);
                var previews = Descendants(window).OfType<AttachmentImagePreview>().ToArray();
                Assert.False(previews[0].CanZoom);
                var portrait = previews[1];
                Assert.True(portrait.CanZoom);
                Assert.True(portrait.OpenButton.Focus());
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Assert.Equal(1, portrait.Overlay.Opacity);
                Assert.True(portrait.Overlay.IsHitTestVisible);
                Assert.Same(vm.OpenAttachmentCommand, portrait.OpenButton.Command);
                var originalWidth = portrait.Preview.ActualWidth;
                portrait.ZoomButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                Assert.True(portrait.Expanded);
                Assert.True(portrait.Preview.ActualWidth > originalWidth);
                Assert.InRange(portrait.Preview.ActualWidth, portrait.ActualWidth - 1, portrait.ActualWidth);
                Assert.True(portrait.Preview.ActualHeight > 360);
                portrait.ZoomButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                Assert.False(portrait.Expanded);
                Assert.InRange(portrait.Preview.ActualWidth, originalWidth - 1, originalWidth + 1);
                portrait.Width = 160;
                window.UpdateLayout();
                Assert.False(portrait.CanZoom);
                portrait.Width = ((BitmapSource)portrait.Preview.Source).PixelWidth + 100;
                window.UpdateLayout();
                Assert.False(portrait.CanZoom);
                portrait.Width = double.NaN;
                window.UpdateLayout();
                Assert.True(portrait.CanZoom);
                portrait.ZoomButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(portrait.Expanded);
                portrait.Width = 160;
                window.UpdateLayout();
                Assert.False(portrait.Expanded);
                Assert.False(portrait.CanZoom);
                portrait.Width = double.NaN;
                window.UpdateLayout();
                previews[0].OpenButton.Focus();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (!portrait.IsMouseOver) Assert.Equal(0, portrait.Overlay.Opacity);
                ((ScrollViewer)window.FindName("ReadingScroll")).ScrollToTop();
                window.UpdateLayout();
                if (Environment.GetEnvironmentVariable("OBK_PREVIEW_CAPTURE_DIR") is { Length: > 0 } capture)
                {
                    Directory.CreateDirectory(capture);
                    var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(window);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    using var output = File.Create(Path.Combine(capture, $"previews-{theme.ToLowerInvariant()}.png"));
                    png.Save(output);
                }
            }
        }
        finally { window.Close(); }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
}
