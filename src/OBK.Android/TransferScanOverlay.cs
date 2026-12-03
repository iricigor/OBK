namespace OBK.AndroidApp;

internal sealed class TransferScanOverlay : GraphicsView, IDrawable
{
    private const string ScanAnimation = "ScanLine";
    private double progress;
    private bool lineVisible;
    private bool detected;

    internal TransferScanOverlay()
    {
        Drawable = this;
        InputTransparent = true;
        AutomationProperties.SetIsInAccessibleTree(this, false);
    }

    internal void StartScanning()
    {
        StopScanning();
        detected = false;
        progress = 0;
        lineVisible = ReaderTheme.AnimationsEnabled;
        if (lineVisible)
        {
            new Animation(value =>
            {
                progress = value;
                lineVisible = ReaderTheme.AnimationsEnabled;
                Invalidate();
            }).Commit(this, ScanAnimation, rate: 33, length: 2200,
                repeat: () => ReaderTheme.AnimationsEnabled);
        }
        Invalidate();
    }

    internal void StopScanning()
    {
        this.AbortAnimation(ScanAnimation);
        lineVisible = false;
        Invalidate();
    }

    internal void ShowDetected()
    {
        StopScanning();
        detected = true;
        Invalidate();
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        var width = dirtyRect.Width;
        var height = dirtyRect.Height;
        var side = Math.Min(300, Math.Min(width, height) - 48);
        if (side <= 0) return;
        var x = (width - side) / 2;
        var y = (height - side) / 2;
        var right = x + side;
        var bottom = y + side;

        canvas.FillColor = Colors.Black.WithAlpha(0.45f);
        canvas.FillRectangle(0, 0, width, y);
        canvas.FillRectangle(0, bottom, width, height - bottom);
        canvas.FillRectangle(0, y, x, side);
        canvas.FillRectangle(right, y, width - right, side);

        var corners = new PathF();
        var arm = Math.Min(28, side / 5);
        corners.MoveTo(x, y + arm);
        corners.LineTo(x, y);
        corners.LineTo(x + arm, y);
        corners.MoveTo(right - arm, y);
        corners.LineTo(right, y);
        corners.LineTo(right, y + arm);
        corners.MoveTo(right, bottom - arm);
        corners.LineTo(right, bottom);
        corners.LineTo(right - arm, bottom);
        corners.MoveTo(x + arm, bottom);
        corners.LineTo(x, bottom);
        corners.LineTo(x, bottom - arm);

        // The dark outline keeps the guide visible even over a white QR background.
        canvas.StrokeColor = Colors.Black.WithAlpha(0.7f);
        canvas.StrokeSize = 6;
        canvas.DrawPath(corners);
        canvas.StrokeColor = detected ? ReaderTheme.DarkStatusGood : Colors.White;
        canvas.StrokeSize = 3;
        canvas.DrawPath(corners);

        if (lineVisible)
        {
            var lineY = y + 12 + (float)progress * (side - 24);
            canvas.StrokeColor = ReaderTheme.DarkAccent.WithAlpha((float)Math.Sin(progress * Math.PI) * 0.8f);
            canvas.StrokeSize = 2;
            canvas.DrawLine(x + 12, lineY, right - 12, lineY);
        }

        if (detected)
        {
            var centerX = width / 2;
            var centerY = height / 2;
            var radius = Math.Min(30, side / 4);
            canvas.FillColor = Colors.Black.WithAlpha(0.8f);
            canvas.FillCircle(centerX, centerY, radius);
            var check = new PathF();
            check.MoveTo(centerX - radius * 0.5f, centerY);
            check.LineTo(centerX - radius * 0.12f, centerY + radius * 0.35f);
            check.LineTo(centerX + radius * 0.5f, centerY - radius * 0.35f);
            canvas.StrokeColor = ReaderTheme.DarkStatusGood;
            canvas.StrokeSize = 4;
            canvas.DrawPath(check);
        }
    }
}
