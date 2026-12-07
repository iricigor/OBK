using OBK.Core.Localization;

namespace OBK.Core;

public enum PdfDisplayMode { FirstPage, FullDocument }

public readonly record struct PdfPageSize(double Width, double Height);

public static class PdfPreview
{
    public const int MaximumPages = 10_000;
    public const double LabelHeight = 28;
    public const double PageGap = 12;

    public static bool Supports(string name) => Path.GetExtension(name).Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    public static void Validate(PdfDisplayMode mode)
    {
        if (!Enum.IsDefined(mode)) throw new ObkException(SharedStrings.PdfPreviewFailed);
    }

    public static void ValidatePages(int count)
    {
        if (count < 1) throw new ObkException(SharedStrings.PdfPreviewFailed);
        if (count > MaximumPages) throw new ObkException(SharedStrings.AttachmentPreviewTooLarge);
    }

    public static (int Width, int Height) RenderSize(PdfPageSize size, int edge)
    {
        if (!double.IsFinite(size.Width) || !double.IsFinite(size.Height) || size.Width <= 0 || size.Height <= 0)
            throw new ObkException(SharedStrings.PdfPreviewFailed);
        var scale = Math.Min(AttachmentPreview.MaximumEdge, Math.Max(1, edge)) / Math.Max(size.Width, size.Height);
        return (Math.Max(1, (int)(size.Width * scale)), Math.Max(1, (int)(size.Height * scale)));
    }
}

/// <summary>Page geometry shared by the two inline, viewport-only renderers.</summary>
public sealed class PdfPreviewLayout
{
    private readonly double[] offsets;
    public IReadOnlyList<PdfPageSize> Pages { get; }
    public double Width { get; }
    public int Count => offsets.Length - 1;
    public double Height => offsets[^1];
    public double Top(int page) => offsets[page];
    public double PageHeight(int page) => offsets[page + 1] - offsets[page] - PdfPreview.LabelHeight - PdfPreview.PageGap;

    public PdfPreviewLayout(IReadOnlyList<PdfPageSize> pages, PdfDisplayMode mode, double width)
    {
        PdfPreview.Validate(mode);
        PdfPreview.ValidatePages(pages.Count);
        if (!double.IsFinite(width) || width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        Pages = pages;
        Width = width;
        offsets = new double[(mode == PdfDisplayMode.FirstPage ? 1 : pages.Count) + 1];
        for (var index = 0; index < Count; index++)
        {
            PdfPreview.RenderSize(pages[index], 1);
            offsets[index + 1] = offsets[index] + Math.Max(1, width * pages[index].Height / pages[index].Width) +
                PdfPreview.LabelHeight + PdfPreview.PageGap;
            if (!double.IsFinite(offsets[index + 1]) || offsets[index + 1] > 16_000_000)
                throw new ObkException(SharedStrings.AttachmentPreviewTooLarge);
        }
    }

    public int[] VisiblePages(double top, double bottom)
    {
        if (bottom <= 0 || top >= Height || bottom <= top) return [];
        var first = Array.BinarySearch(offsets, Math.Max(0, top));
        first = first < 0 ? Math.Max(0, ~first - 1) : first;
        var result = new List<int>();
        for (var index = first; index < Count && offsets[index] < bottom; index++) result.Add(index);
        return result.ToArray();
    }
}
