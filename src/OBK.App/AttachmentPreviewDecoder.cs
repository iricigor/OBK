using OBK.Core;
using OBK.Core.Localization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OBK.App;

public static class AttachmentPreviewDecoder
{
    private static readonly SemaphoreSlim Decoder = new(1);

    public static async Task<BitmapSource> LoadAsync(LocalStore store, Login account, Attachment attachment,
        int edge, CancellationToken cancellation = default)
    {
        await Decoder.WaitAsync(cancellation);
        try
        {
            return await Task.Run(() =>
            {
                var bytes = store.ReadAttachment(account.Url, account.Username, attachment.Identifier,
                    AttachmentPreview.MaximumBytes, cancellation);
                cancellation.ThrowIfCancellationRequested();
                return Decode(bytes, edge);
            }, cancellation);
        }
        finally { Decoder.Release(); }
    }

    public static BitmapSource Decode(byte[] bytes, int edge)
    {
        if (bytes.Length > AttachmentPreview.MaximumBytes)
            throw new ObkException(SharedStrings.AttachmentPreviewTooLarge);
        if (!AttachmentPreview.HasImageSignature(bytes))
            throw new ObkException(SharedStrings.AttachmentPreviewFailed);
        using var source = new MemoryStream(bytes, writable: false);
        var decoder = BitmapDecoder.Create(source, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnDemand);
        if (decoder is not (JpegBitmapDecoder or PngBitmapDecoder))
            throw new ObkException(SharedStrings.AttachmentPreviewFailed);
        var frame = decoder.Frames[0];
        var size = AttachmentPreview.DecodeSize(frame.PixelWidth, frame.PixelHeight, edge);
        using var input = new MemoryStream(bytes, writable: false);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = size.Width;
        image.DecodePixelHeight = size.Height;
        image.StreamSource = input;
        image.EndInit();
        var thumbnail = new WriteableBitmap(new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0));
        thumbnail.Freeze();
        return thumbnail;
    }
}
