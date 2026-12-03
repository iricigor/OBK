using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;
using ZXing.Net.Maui;
using ZXing.Net.Maui.Controls;

namespace OBK.AndroidApp;

/// <summary>Scans the encrypted account QR code shown by OBK on Windows.</summary>
internal sealed class TransferScanPage : ContentPage
{
    private readonly Action<Login> imported;
    private readonly Label status = new() { Text = AppStrings.ScanInstructions, Padding = new Thickness(24, 16) };
    private readonly Grid layout = new() { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)] };
    private readonly Grid preview = new() { BackgroundColor = Colors.Black };
    private readonly TransferScanOverlay overlay = new();
    private CameraBarcodeReaderView? camera;
    private CancellationTokenSource? scanSession;
    private Window? scanWindow;
    private bool appearing;
    private bool scanned;

    private TransferScanPage(Action<Login> imported)
    {
        this.imported = imported;
        Title = AppStrings.ScanTitle;
        layout.Add(status, 0, 0);
        preview.Add(overlay);
        layout.Add(preview, 0, 1);
        Content = layout;
        ReaderTheme.Apply(this);
    }

    /// <summary>Asks for camera access only now, when the user has chosen to scan.</summary>
    public static async Task OpenAsync(Page owner, Action<Login> imported)
    {
        var permission = await Permissions.CheckStatusAsync<Permissions.Camera>();
        if (permission != PermissionStatus.Granted)
            permission = await Permissions.RequestAsync<Permissions.Camera>();
        if (permission != PermissionStatus.Granted)
        {
            await owner.DisplayAlertAsync(AppStrings.ScanCameraDeniedTitle, AppStrings.ScanCameraDenied, AppStrings.AlertOkButton);
            return;
        }
        await owner.Navigation.PushAsync(new TransferScanPage(imported));
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        appearing = true;
        scanWindow = Window;
        if (scanWindow is not null)
        {
            scanWindow.Activated += WindowActivated;
            scanWindow.Deactivated += WindowDeactivated;
            scanWindow.Stopped += WindowDeactivated;
        }
        StartScanning();
    }

    protected override void OnDisappearing()
    {
        appearing = false;
        if (scanWindow is not null)
        {
            scanWindow.Activated -= WindowActivated;
            scanWindow.Deactivated -= WindowDeactivated;
            scanWindow.Stopped -= WindowDeactivated;
            scanWindow = null;
        }
        StopScanning();
        base.OnDisappearing();
    }

    private void WindowActivated(object? sender, EventArgs args) => StartScanning();

    private void WindowDeactivated(object? sender, EventArgs args) => StopScanning();

    private void StartScanning()
    {
        if (!appearing || camera is not null) return;
        scanned = false;
        status.Text = AppStrings.ScanInstructions;
        scanSession = new CancellationTokenSource();
        camera = new CameraBarcodeReaderView
        {
            Options = new BarcodeReaderOptions { Formats = BarcodeFormat.QrCode, AutoRotate = true, Multiple = false },
            IsDetecting = true
        };
        camera.BarcodesDetected += Detected;
        preview.Children.Insert(0, camera);
        overlay.StartScanning();
    }

    private void StopScanning()
    {
        scanSession?.Cancel();
        scanSession?.Dispose();
        scanSession = null;
        overlay.StopScanning();
        StopCamera();
    }

    private void StopCamera()
    {
        if (camera is null) return;
        camera.IsDetecting = false;
        camera.BarcodesDetected -= Detected;
        preview.Remove(camera);
        camera.Handler?.DisconnectHandler();
        camera = null;
    }

    private void Detected(object? sender, BarcodeDetectionEventArgs e)
    {
        var value = e.Results.FirstOrDefault()?.Value;
        if (value is null) return;
        MainThread.BeginInvokeOnMainThread(async () => await ConfirmDetectionAsync(sender, value));
    }

    private async Task ConfirmDetectionAsync(object? sender, string value)
    {
        // A camera callback can be queued before Back or before the app loses focus.
        if (sender is not CameraBarcodeReaderView source || !ReferenceEquals(source, camera) || scanned || scanSession is null ||
            Navigation.NavigationStack.LastOrDefault() != this) return;
        if (!CredentialTransfer.IsTransferCode(value))
        {
            status.Text = SharedStrings.ErrorTransferNotObkCode;
            return;
        }
        var cancellation = scanSession.Token;
        scanned = true;
        source.IsDetecting = false;
        overlay.ShowDetected();
        status.Text = AppStrings.ScanDetected;
        SemanticScreenReader.Default.Announce(AppStrings.ScanDetected);
        try { await Task.Delay(300, cancellation); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return; }
        if (cancellation.IsCancellationRequested || Navigation.NavigationStack.LastOrDefault() != this) return;
        Navigation.InsertPageBefore(new TransferUnlockPage(value.Trim(), imported), this);
        await Navigation.PopAsync();
    }
}

/// <summary>Decrypts a scanned code with the words shown on the PC; nothing is signed in or saved here.</summary>
internal sealed class TransferUnlockPage : ContentPage
{
    private readonly string code;
    private readonly Action<Login> imported;
    private readonly Entry words = new()
    {
        IsTextPredictionEnabled = false, IsSpellCheckEnabled = false,
        Keyboard = Keyboard.Create(KeyboardFlags.None), ReturnType = ReturnType.Done
    };
    private readonly Button unlock = new() { Text = AppStrings.UnlockButton };
    private readonly ActivityIndicator progress = new();
    private readonly Label status = new();
    private bool busy;

    public TransferUnlockPage(string code, Action<Login> imported)
    {
        this.code = code;
        this.imported = imported;
        Title = AppStrings.UnlockTitle;
        unlock.Clicked += async (_, _) => await UnlockAsync();
        words.Completed += async (_, _) => await UnlockAsync();
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 24,
                Spacing = 12,
                Children =
                {
                    new Label { Text = AppStrings.UnlockInstructions, FontSize = 18 },
                    new Label { Text = AppStrings.UnlockWordsLabel }, words,
                    unlock, progress, status,
                    new Label { Text = AppStrings.UnlockHint, FontSize = 13 }
                }
            }
        };
        ReaderTheme.Apply(this);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        words.Focus();
    }

    private async Task UnlockAsync()
    {
        if (busy) return;
        busy = true;
        unlock.IsEnabled = words.IsEnabled = false;
        progress.IsRunning = true;
        status.Text = AppStrings.UnlockWorking;
        try
        {
            var passphrase = words.Text ?? "";
            var login = await Task.Run(() => CredentialTransfer.Open(code, passphrase));
            words.Text = "";
            imported(login);
            await Navigation.PopAsync();
        }
        catch (ObkException error)
        {
            status.Text = error.Message;
            await DisplayAlertAsync(AppStrings.UnlockFailedTitle, error.Message, AppStrings.AlertOkButton);
        }
        finally
        {
            busy = false;
            unlock.IsEnabled = words.IsEnabled = true;
            progress.IsRunning = false;
        }
    }
}
