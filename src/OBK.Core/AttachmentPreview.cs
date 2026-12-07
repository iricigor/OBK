using OBK.Core.Localization;

namespace OBK.Core;

public static class AttachmentPreview
{
    public const int MaximumBytes = 20 * 1024 * 1024;
    public const int MaximumEdge = 2048;
    public const long MaximumSourcePixels = 32_000_000;
    private const int PagePixelBudget = 8 * 1024 * 1024;

    public static bool Supports(string name) =>
        Path.GetExtension(name).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png";

    public static bool HasImageSignature(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ||
        (bytes.Length >= 3 && bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255);

    // Divide the decoded-pixel budget across the message, not just each individual image.
    public static int EdgeFor(int imageCount) =>
        Math.Min(MaximumEdge, Math.Max(1, (int)Math.Sqrt(PagePixelBudget / (double)Math.Max(1, imageCount))));

    public static (int Width, int Height) DecodeSize(int width, int height, int edge)
    {
        if (width <= 0 || height <= 0)
            throw new ObkException(SharedStrings.AttachmentPreviewFailed);
        if ((long)width * height > MaximumSourcePixels)
            throw new ObkException(SharedStrings.AttachmentPreviewTooLarge);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(edge);
        var scale = Math.Min(1, Math.Min(edge, MaximumEdge) / (double)Math.Max(width, height));
        return (Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)));
    }
}
