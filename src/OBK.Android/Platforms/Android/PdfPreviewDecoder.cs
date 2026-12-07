using Android.Graphics;
using Android.Graphics.Pdf;
using Android.OS;
using Android.OS.Storage;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal static class PdfPreviewDecoder
{
    private static readonly SemaphoreSlim Decoder = new(1);
    private static readonly Lazy<Handler> Reads = new(() =>
    {
        var thread = new HandlerThread("obk-pdf-cache");
        thread.Start();
        return new Handler(thread.Looper!);
    });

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
        await Decoder.WaitAsync(cancellation);
        try
        {
            return await Task.Run(() =>
            {
                var bytes = store.ReadAttachment(account.Url, account.Username, attachment.Identifier,
                    AttachmentPreview.MaximumBytes, cancellation);
                var callback = new MemoryFile(bytes);
                using var manager = (StorageManager)global::Android.App.Application.Context.GetSystemService(
                    global::Android.Content.Context.StorageService)!;
                using var descriptor = manager.OpenProxyFileDescriptor(ParcelFileMode.ReadOnly, callback, Reads.Value) ??
                    throw new ObkException(SharedStrings.PdfPreviewFailed);
                PdfRenderer? document = null;
                try
                {
                    cancellation.ThrowIfCancellationRequested();
                    document = new PdfRenderer(descriptor);
                    return read(document);
                }
                finally
                {
                    if (document is null) descriptor.Close();
                    else { document.Close(); document.Dispose(); }
                }
            }, cancellation);
        }
        finally { Decoder.Release(); }
    }

    // AppFuse supplies a seekable descriptor from these bytes; no decrypted file is exported.
    private sealed class MemoryFile(byte[] bytes) : ProxyFileDescriptorCallback
    {
        public override long OnGetSize() => bytes.Length;
        public override int OnRead(long offset, int size, byte[]? data)
        {
            if (offset < 0 || data is null) throw new global::Android.Systems.ErrnoException("read", global::Android.Systems.OsConstants.Einval);
            var count = (int)Math.Min(Math.Min(size, data.Length), Math.Max(0, bytes.Length - offset));
            if (count == 0) return 0;
            Array.Copy(bytes, offset, data, 0, count);
            return count;
        }
        public override void OnRelease() => bytes = [];
    }
}
