using OBK.App.Localization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OBK.App;

public partial class AttachmentImagePreview : UserControl
{
    internal bool Expanded { get; private set; }
    internal bool CanZoom => ZoomButton.Visibility == Visibility.Visible;

    public AttachmentImagePreview() => InitializeComponent();

    private void PreviewSizeChanged(object sender, SizeChangedEventArgs e) => UpdateZoom();

    private void PreviewSourceUpdated(object sender, DataTransferEventArgs e)
    {
        Expanded = false;
        UpdateZoom();
    }

    private void ToggleZoom(object sender, RoutedEventArgs e)
    {
        Expanded = !Expanded;
        UpdateZoom();
    }

    private void UpdateZoom()
    {
        if (Preview is null || ZoomButton is null) return;
        var source = Preview.Source as BitmapSource;
        var normalWidth = source is null ? 0 : Math.Min(source.Width, 360d * source.PixelWidth / source.PixelHeight);
        var canZoom = source is not null && ActualWidth > normalWidth + 1 &&
            source.PixelWidth >= ActualWidth * VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (!canZoom) Expanded = false;
        Preview.MaxHeight = Expanded ? double.PositiveInfinity : 360;
        Preview.Width = Expanded ? ActualWidth : double.NaN;
        ZoomButton.Visibility = canZoom ? Visibility.Visible : Visibility.Collapsed;
        var label = Expanded ? AppStrings.AttachmentPreviewRestore : AppStrings.AttachmentPreviewExpand;
        ZoomButton.ToolTip = label;
        AutomationProperties.SetName(ZoomButton, label);
        ZoomIcon.Text = Expanded ? "\uE73F" : "\uE740";
    }
}
