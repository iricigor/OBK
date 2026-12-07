using Android.Graphics;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal static class AttachmentPreviewDecoder
{
    private static readonly SemaphoreSlim Decoder = new(1);

    public static async Task<byte[]> LoadAsync(LocalStore store, Login account, Attachment attachment,
        int edge, CancellationToken cancellation)
    {
        await Decoder.WaitAsync(cancellation);
        try
        {
            return await Task.Run(() =>
            {
                var bytes = store.ReadAttachment(account.Url, account.Username, attachment.Identifier,
                    AttachmentPreview.MaximumBytes, cancellation);
                if (!AttachmentPreview.HasImageSignature(bytes))
                    throw new ObkException(SharedStrings.AttachmentPreviewFailed);
                using var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
                using var header = BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, bounds);
                if (bounds.OutMimeType is not ("image/jpeg" or "image/png"))
                    throw new ObkException(SharedStrings.AttachmentPreviewFailed);
                var size = AttachmentPreview.DecodeSize(bounds.OutWidth, bounds.OutHeight, edge);
                var sample = 1;
                while ((bounds.OutWidth + sample - 1) / sample > edge ||
                       (bounds.OutHeight + sample - 1) / sample > edge)
                    sample *= 2;
                cancellation.ThrowIfCancellationRequested();
                using var options = new BitmapFactory.Options { InSampleSize = sample, InPreferredConfig = Bitmap.Config.Argb8888 };
                using var bitmap = BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, options) ??
                    throw new ObkException(SharedStrings.AttachmentPreviewFailed);
                // Stream-backed MAUI sources can be requested repeatedly; retain only a bounded thumbnail.
                using var output = new MemoryStream();
                if (bitmap.Width > size.Width || bitmap.Height > size.Height)
                {
                    using var scaled = Bitmap.CreateScaledBitmap(bitmap, size.Width, size.Height, true) ??
                        throw new ObkException(SharedStrings.AttachmentPreviewFailed);
                    if (!scaled.Compress(Bitmap.CompressFormat.Png!, 100, output))
                        throw new ObkException(SharedStrings.AttachmentPreviewFailed);
                }
                else if (!bitmap.Compress(Bitmap.CompressFormat.Png!, 100, output))
                    throw new ObkException(SharedStrings.AttachmentPreviewFailed);
                cancellation.ThrowIfCancellationRequested();
                return output.ToArray();
            }, cancellation);
        }
        finally { Decoder.Release(); }
    }
}
