using Android.Graphics;
using Android.Graphics.Pdf;
using Android.OS;
using Android.Systems;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal static class PdfPreviewDecoder
{
    private static readonly SemaphoreSlim Decoder = new(1);
    internal static bool IsSupported => OperatingSystem.IsAndroidVersionAtLeast(30);

    internal static Task<PdfPageSize[]> DescribeAsync(LocalStore store, Login account, Attachment attachment,
        CancellationToken cancellation) => ReadAsync(store, account, attachment, document =>
        {
            PdfPreview.ValidatePages(document.PageCount);
            var pages = new PdfPageSize[document.PageCount];
            for (var index = 0; index < pages.Length; index++)
            {
                cancellation.ThrowIfCancellationRequested();
                using var page = document.OpenPage(index)!;
                try { pages[index] = new(page.Width, page.Height); }
                finally { page.Close(); }
            }
            return pages;
        }, cancellation);

    internal static Task<Dictionary<int, byte[]>> RenderAsync(LocalStore store, Login account, Attachment attachment,
        int[] indices, int edge, CancellationToken cancellation) => ReadAsync(store, account, attachment, document =>
        {
            var result = new Dictionary<int, byte[]>();
            foreach (var index in indices)
            {
                cancellation.ThrowIfCancellationRequested();
                using var page = document.OpenPage(index)!;
                try
                {
                    var size = PdfPreview.RenderSize(new(page.Width, page.Height), edge);
                    using var bitmap = Bitmap.CreateBitmap(size.Width, size.Height, Bitmap.Config.Argb8888!) ??
                        throw new ObkException(SharedStrings.PdfPreviewFailed);
                    bitmap.EraseColor(global::Android.Graphics.Color.White);
                    page.Render(bitmap, null, null, PdfRenderMode.ForDisplay);
                    cancellation.ThrowIfCancellationRequested();
                    using var output = new MemoryStream();
                    if (!bitmap.Compress(Bitmap.CompressFormat.Png!, 100, output))
                        throw new ObkException(SharedStrings.PdfPreviewFailed);
                    result.Add(index, output.ToArray());
                }
                finally { page.Close(); }
            }
            return result;
        }, cancellation);

    private static async Task<T> ReadAsync<T>(LocalStore store, Login account, Attachment attachment,
        Func<PdfRenderer, T> read, CancellationToken cancellation)
    {
        if (!IsSupported) throw new ObkException(SharedStrings.PdfPreviewFailed);
        await Decoder.WaitAsync(cancellation);
        try
        {
            return await Task.Run(() =>
            {
                var bytes = store.ReadAttachment(account.Url, account.Username, attachment.Identifier,
                    AttachmentPreview.MaximumBytes, cancellation);
                if (!OperatingSystem.IsAndroidVersionAtLeast(30))
                    throw new ObkException(SharedStrings.PdfPreviewFailed);
                using var file = Os.Memfd_create("obk-pdf", 0);
                try
                {
                    for (var offset = 0; offset < bytes.Length;)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        var written = Os.Write(file, bytes, offset, bytes.Length - offset);
                        if (written <= 0) throw new ObkException(SharedStrings.PdfPreviewFailed);
                        offset += written;
                    }
                    Os.Lseek(file, 0, OsConstants.SeekSet);
                    cancellation.ThrowIfCancellationRequested();
                    using var descriptor = ParcelFileDescriptor.Dup(file) ??
                        throw new ObkException(SharedStrings.PdfPreviewFailed);
                    PdfRenderer? document = null;
                    try
                    {
                        document = new PdfRenderer(descriptor);
                        return read(document);
                    }
                    finally
                    {
                        if (document is null) descriptor.Close();
                        else { document.Close(); document.Dispose(); }
                    }
                }
                finally { Os.Close(file); }
            }, cancellation);
        }
        catch (ErrnoException error)
        {
            throw new ObkException(SharedStrings.PdfPreviewFailed, error);
        }
        finally { Decoder.Release(); }
    }
}
