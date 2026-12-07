using OBK.Core;
using OBK.Core.Localization;
using System.IO;
using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace OBK.App;

internal static class PdfPreviewDecoder
{
    private static readonly SemaphoreSlim Decoder = new(1);

    internal static Task<PdfPageSize[]> DescribeAsync(LocalStore store, Login account, Attachment attachment,
        CancellationToken cancellation) => ReadAsync(store, account, attachment, document =>
        {
            PdfPreview.ValidatePages((int)document.PageCount);
            var pages = new PdfPageSize[document.PageCount];
            for (var index = 0; index < pages.Length; index++)
            {
                cancellation.ThrowIfCancellationRequested();
                using var page = document.GetPage((uint)index);
                pages[index] = new(page.Size.Width, page.Size.Height);
            }
            return Task.FromResult(pages);
        }, cancellation);

    internal static Task<Dictionary<int, BitmapSource>> RenderAsync(LocalStore store, Login account,
        Attachment attachment, int[] indices, int edge, CancellationToken cancellation) =>
        ReadAsync(store, account, attachment, async document =>
        {
            var result = new Dictionary<int, BitmapSource>();
            foreach (var index in indices)
            {
                cancellation.ThrowIfCancellationRequested();
                using var page = document.GetPage((uint)index);
                var size = PdfPreview.RenderSize(new(page.Size.Width, page.Size.Height), edge);
                using var output = new InMemoryRandomAccessStream();
                await page.RenderToStreamAsync(output, new PdfPageRenderOptions
                {
                    DestinationWidth = (uint)size.Width, DestinationHeight = (uint)size.Height
                });
                cancellation.ThrowIfCancellationRequested();
                output.Seek(0);
                using var input = output.AsStreamForRead();
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = input;
                bitmap.EndInit();
                bitmap.Freeze();
                result.Add(index, bitmap);
            }
            return result;
        }, cancellation);

    private static async Task<T> ReadAsync<T>(LocalStore store, Login account, Attachment attachment,
        Func<PdfDocument, Task<T>> read, CancellationToken cancellation)
    {
        await Decoder.WaitAsync(cancellation);
        try
        {
            return await Task.Run(async () =>
            {
                var bytes = store.ReadAttachment(account.Url, account.Username, attachment.Identifier,
                    AttachmentPreview.MaximumBytes, cancellation);
                using var input = new InMemoryRandomAccessStream();
                using (var writer = new DataWriter(input))
                {
                    writer.WriteBytes(bytes);
                    await writer.StoreAsync();
                    writer.DetachStream();
                }
                cancellation.ThrowIfCancellationRequested();
                var document = await PdfDocument.LoadFromStreamAsync(input);
                return await read(document);
            }, cancellation);
        }
        finally { Decoder.Release(); }
    }
}
