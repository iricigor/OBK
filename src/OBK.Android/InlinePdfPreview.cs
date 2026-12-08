using OBK.Core;
using OBK.Core.Localization;
using OBK.AndroidApp.Localization;

namespace OBK.AndroidApp;

internal sealed class InlinePdfPreview(LocalStore store, Login account, Attachment attachment, int documentCount,
    ScrollView scroll) : AbsoluteLayout
{
    private PdfPageSize[]? pages;
    private PdfPreviewLayout? layout;
    private PdfDisplayMode mode;
    private bool available;
    private bool active;
    private bool failed;
    private bool working;
    private bool pending;
    private CancellationTokenSource cancellation = new();
    private readonly Dictionary<int, byte[]> images = [];

    internal void Configure(bool cached, PdfDisplayMode displayMode)
    {
        if (active && available == cached && mode == displayMode) { Refresh(); return; }
        Stop();
        cancellation.Dispose();
        cancellation = new();
        mode = displayMode;
        available = cached;
        IsVisible = cached;
        active = true;
        failed = false;
        HeightRequest = 48;
        Refresh();
    }

    internal void Stop()
    {
        active = false;
        cancellation.Cancel();
        images.Clear();
        ClearPages();
        pages = null;
        layout = null;
    }

    private (double Top, double Bottom) Viewport()
    {
        double offset = 0;
        Element? child = this;
        while (child is VisualElement view && child != scroll.Content)
        {
            offset += view.Y;
            child = child.Parent;
        }
        return (scroll.ScrollY - offset, scroll.ScrollY - offset + scroll.Height);
    }

    internal async void Refresh()
    {
        pending = true;
        if (working) return;
        working = true;
        try
        {
            while (pending)
            {
                pending = false;
                var token = cancellation.Token;
                try { await RefreshAsync(token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                catch (Exception error) when (error is ObkException or IOException or ArgumentException or
                    Java.IO.IOException or Java.Lang.RuntimeException)
                {
                    if (token.IsCancellationRequested) continue;
                    failed = true;
                    images.Clear();
                    HeightRequest = 100;
                    ShowStatus(error is ObkException
                        ? error.Message == SharedStrings.AttachmentPreviewTooLarge ? SharedStrings.PdfPreviewTooLarge : error.Message
                        : SharedStrings.PdfPreviewFailed);
                }
            }
        }
        finally { working = false; }
    }

    private async Task RefreshAsync(CancellationToken token)
    {
        if (!active || !available || failed || Width <= 1 || scroll.Height <= 0) return;
        if (!PdfPreviewDecoder.IsSupported)
        {
            failed = true;
            HeightRequest = 100;
            ShowStatus(AppStrings.PdfPreviewRequiresAndroid11);
            return;
        }
        var viewport = Viewport();
        if (viewport.Bottom <= 0 || viewport.Top >= HeightRequest)
        {
            images.Clear();
            ClearPages();
            return;
        }
        if (pages is null)
        {
            ShowStatus(SharedStrings.PdfPreviewLoading);
            var described = await PdfPreviewDecoder.DescribeAsync(store, account, attachment, token);
            token.ThrowIfCancellationRequested();
            pages = described;
        }
        if (layout is null || layout.Width != Width)
        {
            layout = new(pages, mode, Width);
            HeightRequest = layout.Height;
            images.Clear();
        }
        var geometry = layout;
        var indices = geometry.VisiblePages(viewport.Top, viewport.Bottom);
        if (images.Count == indices.Length && indices.All(images.ContainsKey)) return;
        images.Clear();
        DrawPages(geometry, indices);
        if (indices.Length == 0) return;
        var edge = AttachmentPreview.EdgeFor(Math.Max(1, documentCount) * indices.Length);
        var rendered = await PdfPreviewDecoder.RenderAsync(store, account, attachment, indices, edge, token);
        token.ThrowIfCancellationRequested();
        viewport = Viewport();
        if (geometry != layout || !indices.SequenceEqual(geometry.VisiblePages(viewport.Top, viewport.Bottom)))
        {
            pending = true;
            return;
        }
        foreach (var pair in rendered) images.Add(pair.Key, pair.Value);
        DrawPages(geometry, indices);
    }

    private void ShowStatus(string text)
    {
        ClearPages();
        var label = new Label { Text = text, LineBreakMode = LineBreakMode.WordWrap, FontSize = 13 };
        AddAt(label, 0, Width, HeightRequest);
    }

    private void DrawPages(PdfPreviewLayout geometry, int[] indices)
    {
        ClearPages();
        foreach (var index in indices)
        {
            var text = Localized.Format(SharedStrings.PdfPageNumber, index + 1, geometry.Pages.Count);
            AddAt(new Label { Text = text, FontSize = 13 }, geometry.Top(index), geometry.Width, PdfPreview.LabelHeight);
            var image = new Image { Aspect = Aspect.Fill, BackgroundColor = Colors.White };
            if (images.TryGetValue(index, out var bytes))
                image.Source = ImageSource.FromStream(() => new MemoryStream(bytes, writable: false));
            SemanticProperties.SetDescription(image, text);
            AddAt(image, geometry.Top(index) + PdfPreview.LabelHeight, geometry.Width, geometry.PageHeight(index));
        }
    }

    private void AddAt(View child, double top, double width, double height)
    {
        SetLayoutBounds((BindableObject)child, new Rect(0, top, Math.Max(1, width), height));
        Children.Add(child);
    }

    private void ClearPages()
    {
        foreach (var image in Children.OfType<Image>()) image.Source = null;
        Children.Clear();
    }
}
