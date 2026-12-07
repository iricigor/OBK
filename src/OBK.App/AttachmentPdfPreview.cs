using OBK.Core;
using OBK.Core.Localization;
using OBK.App.Localization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OBK.App;

public sealed class AttachmentPdfPreview : Canvas
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item),
        typeof(AttachmentRow), typeof(AttachmentPdfPreview), new PropertyMetadata(null, Changed));
    public static readonly DependencyProperty CachedProperty = DependencyProperty.Register(nameof(Cached),
        typeof(bool), typeof(AttachmentPdfPreview), new PropertyMetadata(false, Changed));
    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(nameof(Mode),
        typeof(PdfDisplayMode), typeof(AttachmentPdfPreview), new PropertyMetadata(PdfDisplayMode.FirstPage, Changed));
    public AttachmentRow? Item { get => (AttachmentRow?)GetValue(ItemProperty); set => SetValue(ItemProperty, value); }
    public bool Cached { get => (bool)GetValue(CachedProperty); set => SetValue(CachedProperty, value); }
    public PdfDisplayMode Mode { get => (PdfDisplayMode)GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    private ScrollViewer? scroll;
    private PdfPageSize[]? pages;
    private PdfPreviewLayout? layout;
    private readonly Dictionary<int, BitmapSource> images = [];
    private CancellationTokenSource cancellation = new();
    private bool working;
    private bool pending;
    private bool failed;
    private string failureText = "";

    public AttachmentPdfPreview()
    {
        Height = 48;
        ClipToBounds = true;
        Loaded += (_, _) =>
        {
            DependencyObject? parent = VisualTreeHelper.GetParent(this);
            while (parent is not null && parent is not ScrollViewer) parent = VisualTreeHelper.GetParent(parent);
            scroll = parent as ScrollViewer;
            if (scroll is not null) scroll.ScrollChanged += Scrolled;
            Reset();
        };
        Unloaded += (_, _) =>
        {
            if (scroll is not null) scroll.ScrollChanged -= Scrolled;
            scroll = null;
            cancellation.Cancel();
            images.Clear();
            Children.Clear();
            pages = null;
        };
        SizeChanged += (_, _) => QueueRefresh();
        IsVisibleChanged += (_, _) =>
        {
            cancellation.Cancel();
            cancellation.Dispose();
            cancellation = new();
            images.Clear();
            Children.Clear();
            if (IsVisible) QueueRefresh();
        };
    }

    private static void Changed(DependencyObject target, DependencyPropertyChangedEventArgs _) =>
        ((AttachmentPdfPreview)target).Reset();
    private void Scrolled(object sender, ScrollChangedEventArgs e) => QueueRefresh();

    private void Reset()
    {
        cancellation.Cancel();
        cancellation.Dispose();
        cancellation = new();
        pages = null;
        layout = null;
        images.Clear();
        Children.Clear();
        failed = false;
        Height = 48;
        QueueRefresh();
    }

    private (double Top, double Bottom) Viewport()
    {
        var top = -TranslatePoint(new Point(), scroll!).Y;
        return (top, top + scroll!.ViewportHeight);
    }

    private async void QueueRefresh()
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
                catch (Exception error) when (error is ObkException or IOException or COMException or
                    ArgumentException or NotSupportedException or InvalidOperationException)
                {
                    if (token.IsCancellationRequested) continue;
                    failed = true;
                    images.Clear();
                    Height = 80;
                    failureText = error is ObkException
                        ? error.Message == SharedStrings.AttachmentPreviewTooLarge ? SharedStrings.PdfPreviewTooLarge : error.Message
                        : SharedStrings.PdfPreviewFailed;
                    ShowStatus(failureText);
                }
            }
        }
        finally { working = false; }
    }

    private async Task RefreshAsync(CancellationToken token)
    {
        if (!IsLoaded || !IsVisible || scroll is null || ActualWidth <= 1 || Item is not { } row) return;
        var viewport = Viewport();
        if (viewport.Bottom <= 0 || viewport.Top >= Height)
        {
            images.Clear();
            Children.Clear();
            return;
        }
        if (failed) { ShowStatus(failureText); return; }
        if (!Cached) { ShowStatus(row.Size); return; }
        if (pages is null)
        {
            ShowStatus(SharedStrings.PdfPreviewLoading);
            var described = await PdfPreviewDecoder.DescribeAsync(row.Owner.Store, row.Account, row.Attachment, token);
            token.ThrowIfCancellationRequested();
            pages = described;
        }
        if (layout is null || layout.Width != ActualWidth)
        {
            layout = new(pages, Mode, ActualWidth);
            Height = layout.Height;
            images.Clear();
        }
        var geometry = layout;
        var indices = geometry.VisiblePages(viewport.Top, viewport.Bottom);
        if (images.Count == indices.Length && indices.All(images.ContainsKey)) return;
        images.Clear();
        DrawPages(geometry, indices);
        if (indices.Length == 0) return;
        var edge = AttachmentPreview.EdgeFor(Math.Max(1, row.Owner.PdfAttachments.Count) * indices.Length);
        var rendered = await PdfPreviewDecoder.RenderAsync(row.Owner.Store, row.Account, row.Attachment, indices, edge, token);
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
        Children.Clear();
        var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Width = ActualWidth };
        label.Measure(new Size(ActualWidth, double.PositiveInfinity));
        Height = Math.Max(48, label.DesiredSize.Height);
        Children.Add(label);
    }

    private void DrawPages(PdfPreviewLayout geometry, int[] indices)
    {
        Children.Clear();
        foreach (var index in indices)
        {
            var label = Localized.Format(SharedStrings.PdfPageNumber, index + 1, geometry.Pages.Count);
            var number = new TextBlock { Text = label, Height = PdfPreview.LabelHeight, Width = geometry.Width };
            SetTop(number, geometry.Top(index));
            Children.Add(number);
            var page = new Border
            {
                Background = Brushes.White, Width = geometry.Width, Height = geometry.PageHeight(index)
            };
            var content = new Grid();
            content.Children.Add(new Image { Source = images.GetValueOrDefault(index), Stretch = Stretch.Fill });
            content.Children.Add(CreateActions(page));
            page.Child = content;
            System.Windows.Automation.AutomationProperties.SetName(page, label);
            SetTop(page, geometry.Top(index) + PdfPreview.LabelHeight);
            Children.Add(page);
        }
    }

    private Canvas CreateActions(Border page)
    {
        var overlay = new Border
        {
            DataContext = Item, Padding = new Thickness(4), CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1)
        };
        overlay.SetResourceReference(BackgroundProperty, "AppBackground");
        overlay.SetResourceReference(Border.BorderBrushProperty, "Stroke");
        var style = new Style(typeof(Border));
        style.Setters.Add(new Setter(OpacityProperty, 0d));
        style.Setters.Add(new Setter(IsHitTestVisibleProperty, false));
        foreach (var property in new[] { nameof(IsMouseOver), nameof(IsKeyboardFocusWithin) })
        {
            var trigger = new DataTrigger { Binding = new Binding(property) { Source = page }, Value = true };
            trigger.Setters.Add(new Setter(OpacityProperty, 1d));
            trigger.Setters.Add(new Setter(IsHitTestVisibleProperty, true));
            style.Triggers.Add(trigger);
        }
        overlay.Style = style;
        var buttons = new WrapPanel();
        foreach (var (command, label, icon) in new[]
        {
            (nameof(MainViewModel.OpenAttachmentCommand), AppStrings.AttachmentOpen, "\uE8A7"),
            (nameof(MainViewModel.SaveAttachmentCommand), AppStrings.AttachmentSaveAs, "\uE74E")
        })
        {
            var button = new Button { Style = (Style)FindResource("IconButton"), ToolTip = label };
            button.SetBinding(Button.CommandProperty, new Binding($"Owner.{command}"));
            button.SetBinding(Button.CommandParameterProperty, new Binding());
            System.Windows.Automation.AutomationProperties.SetName(button, label);
            button.Content = new TextBlock { Style = (Style)FindResource("Icon"), Text = icon, FontSize = 16 };
            buttons.Children.Add(button);
        }
        overlay.Child = buttons;
        SetRight(overlay, 8);
        SetTop(overlay, 8);
        var canvas = new Canvas { ClipToBounds = true };
        canvas.Children.Add(overlay);
        return canvas;
    }
}
