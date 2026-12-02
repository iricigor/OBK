using Android.Gms.Extensions;
using OBK.AndroidApp.Localization;
using Xamarin.Google.Android.Play.Core.AppUpdate;
using Xamarin.Google.Android.Play.Core.AppUpdate.Install;
using Xamarin.Google.Android.Play.Core.AppUpdate.Install.Model;

namespace OBK.AndroidApp;

internal sealed class PlayUpdateClient : Java.Lang.Object, IPlayUpdateClient, IInstallStateUpdatedListener
{
    private readonly MainActivity activity;
    private readonly IAppUpdateManager manager;
    private readonly CancellationTokenSource stop = new();
    private AppUpdateInfo? info;

    internal PlayUpdateClient(MainActivity activity)
    {
        this.activity = activity;
        manager = AppUpdateManagerFactory.Create(activity);
        manager.RegisterListener(this);
    }

    public event Action<PlayInstallStatus>? StatusChanged;

    public async Task<PlayUpdateInfo> CheckAsync()
    {
        try
        {
            info?.Dispose();
            info = await manager.GetAppUpdateInfo().AsAsync<AppUpdateInfo>().WaitAsync(stop.Token);
            return new PlayUpdateInfo(info.UpdateAvailability() switch
            {
                UpdateAvailability.UpdateNotAvailable => PlayUpdateAvailability.NotAvailable,
                UpdateAvailability.UpdateAvailable => PlayUpdateAvailability.Available,
                _ => PlayUpdateAvailability.Unknown
            }, info.IsUpdateTypeAllowed(AppUpdateType.Flexible), Status(info.InstallStatus()));
        }
        catch (Exception error) when (error is Java.Lang.Exception or OperationCanceledException)
        {
            throw Failure(error);
        }
    }

    public async Task<PlayConsentResult> StartFlexibleAsync()
    {
        try
        {
            using var update = info ?? throw new InvalidOperationException("Check Play update eligibility before starting consent.");
            info = null;
            using var options = AppUpdateOptions.NewBuilder(AppUpdateType.Flexible).Build();
            using var task = manager.StartUpdateFlow(update, activity, options);
            if (task is null) throw new PlayUpdateException(unavailable: true);
            using var result = await task.AsAsync<Java.Lang.Integer>().WaitAsync(stop.Token);
            return result.IntValue() switch
            {
                (int)global::Android.App.Result.Ok => PlayConsentResult.Accepted,
                (int)global::Android.App.Result.Canceled => PlayConsentResult.Cancelled,
                _ => PlayConsentResult.Failed
            };
        }
        catch (Exception error) when (error is Java.Lang.Exception or OperationCanceledException)
        {
            throw Failure(error);
        }
    }

    public async Task CompleteAsync()
    {
        try { await manager.CompleteUpdate().AsAsync().WaitAsync(stop.Token); }
        catch (Exception error) when (error is Java.Lang.Exception or OperationCanceledException)
        {
            throw Failure(error);
        }
    }

    public void OnStateUpdate(InstallState? state)
    {
        if (state is null || stop.IsCancellationRequested) return;
        if (state.InstallStatus() == InstallStatus.Failed)
            global::Android.Util.Log.Warn("OBK.Updates", $"Play update failed: {state.InstallErrorCode()}.");
        var status = Status(state.InstallStatus());
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (!stop.IsCancellationRequested) StatusChanged?.Invoke(status);
        });
    }

    private static PlayUpdateException Failure(Exception error)
    {
        global::Android.Util.Log.Warn("OBK.Updates", $"Play update operation failed: {error.Message}");
        var unavailable = error is InstallException { ErrorCode:
            InstallErrorCode.ErrorApiNotAvailable or InstallErrorCode.ErrorAppNotOwned or
            InstallErrorCode.ErrorPlayStoreNotFound or InstallErrorCode.ErrorInstallUnavailable or
            InstallErrorCode.ErrorInstallNotAllowed };
        return new PlayUpdateException(unavailable, error);
    }

    private static PlayInstallStatus Status(int status) => status switch
    {
        InstallStatus.Pending or InstallStatus.Downloading => PlayInstallStatus.Downloading,
        InstallStatus.Downloaded => PlayInstallStatus.Downloaded,
        InstallStatus.Installing => PlayInstallStatus.Installing,
        InstallStatus.Installed => PlayInstallStatus.Installed,
        InstallStatus.Canceled => PlayInstallStatus.Cancelled,
        InstallStatus.Failed => PlayInstallStatus.Failed,
        _ => PlayInstallStatus.None
    };

    internal static string Text(PlayUpdateState state) => state switch
    {
        PlayUpdateState.Checking => AppStrings.UpdateChecking,
        PlayUpdateState.Current => AppStrings.UpdateCurrent,
        PlayUpdateState.AwaitingConsent => AppStrings.UpdateConsent,
        PlayUpdateState.Downloading => AppStrings.UpdateDownloading,
        PlayUpdateState.Ready => AppStrings.UpdateReady,
        PlayUpdateState.Installing => AppStrings.UpdateInstalling,
        PlayUpdateState.Cancelled => AppStrings.UpdateCancelled,
        PlayUpdateState.Unavailable => AppStrings.UpdateUnavailable,
        PlayUpdateState.CheckFailed => AppStrings.UpdateCheckFailed,
        PlayUpdateState.DownloadFailed => AppStrings.UpdateDownloadFailed,
        PlayUpdateState.InstallFailed => AppStrings.UpdateInstallFailed,
        _ => AppStrings.UpdateManualNotice
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            stop.Cancel();
            manager.UnregisterListener(this);
            manager.Dispose();
            info?.Dispose();
            stop.Dispose();
        }
        base.Dispose(disposing);
    }
}
