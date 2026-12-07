namespace OBK.AndroidApp;

internal enum PlayUpdateState
{
    Idle, Checking, Current, AwaitingConsent, Downloading, Ready, Installing,
    Cancelled, Unavailable, CheckFailed, DownloadFailed, InstallFailed
}

internal enum PlayInstallStatus { None, Downloading, Downloaded, Installing, Installed, Cancelled, Failed }
internal enum PlayUpdateAvailability { Unknown, NotAvailable, Available }
internal enum PlayConsentResult { Accepted, Cancelled, Failed }

internal sealed record PlayUpdateInfo(PlayUpdateAvailability Availability, bool FlexibleAllowed, PlayInstallStatus Status);

internal sealed class PlayUpdateException(bool unavailable, Exception? inner = null)
    : Exception("Google Play update operation failed.", inner)
{
    internal bool Unavailable { get; } = unavailable;
}

internal interface IPlayUpdateClient : IDisposable
{
    event Action<PlayInstallStatus>? StatusChanged;
    Task<PlayUpdateInfo> CheckAsync();
    Task<PlayConsentResult> StartFlexibleAsync();
    Task CompleteAsync();
}

internal sealed class PlayUpdateManager : IDisposable
{
    private readonly IPlayUpdateClient client;
    private bool disposed;
    private bool downloaded;
    private bool available;
    private int revision;

    internal PlayUpdateManager(IPlayUpdateClient client)
    {
        this.client = client;
        client.StatusChanged += OnStatusChanged;
    }

    internal event Action? Changed;
    internal PlayUpdateState State { get; private set; }
    internal bool Busy { get; private set; }
    internal bool HasAvailableUpdate => !disposed && available;
    internal bool CanRestart => !disposed && downloaded && !Busy && State != PlayUpdateState.Installing;
    internal bool CanCheck => !disposed && !Busy && !downloaded &&
        State is not (PlayUpdateState.Downloading or PlayUpdateState.Installing);

    internal Task CheckAsync() => QueryAsync(requestConsent: true);
    internal Task ResumeAsync() => QueryAsync(requestConsent: false);

    private async Task QueryAsync(bool requestConsent)
    {
        if (disposed || Busy || (requestConsent && !CanCheck)) return;
        Busy = true;
        if (requestConsent) State = PlayUpdateState.Checking;
        Changed?.Invoke();
        var observed = revision;
        try
        {
            var info = await client.CheckAsync();
            if (disposed || observed != revision) return;
            available = info.Availability == PlayUpdateAvailability.Available && info.FlexibleAllowed;
            if ((info.Status is not (PlayInstallStatus.Cancelled or PlayInstallStatus.Failed) || !requestConsent) &&
                ApplyStatus(info.Status)) return;
            if (!requestConsent)
            {
                if (downloaded || State is PlayUpdateState.Current or PlayUpdateState.Downloading or PlayUpdateState.Installing)
                {
                    downloaded = false;
                    State = PlayUpdateState.Idle;
                }
                return;
            }
            if (info.Availability == PlayUpdateAvailability.NotAvailable)
            {
                downloaded = false;
                State = PlayUpdateState.Current;
                return;
            }
            if (info.Availability != PlayUpdateAvailability.Available || !info.FlexibleAllowed)
            {
                State = PlayUpdateState.Unavailable;
                return;
            }
            State = PlayUpdateState.AwaitingConsent;
            Changed?.Invoke();
            var result = await client.StartFlexibleAsync();
            // A fast download can finish before the consent activity returns.
            if (disposed || observed != revision) return;
            State = result switch
            {
                PlayConsentResult.Accepted => PlayUpdateState.Downloading,
                PlayConsentResult.Cancelled => PlayUpdateState.Cancelled,
                _ => PlayUpdateState.DownloadFailed
            };
            if (result == PlayConsentResult.Accepted) available = false;
        }
        catch (PlayUpdateException error)
        {
            if (!disposed && observed == revision &&
                State is not (PlayUpdateState.Downloading or PlayUpdateState.Installing or PlayUpdateState.Ready))
                State = error.Unavailable ? PlayUpdateState.Unavailable :
                    State == PlayUpdateState.AwaitingConsent ? PlayUpdateState.DownloadFailed : PlayUpdateState.CheckFailed;
        }
        finally
        {
            Busy = false;
            if (!disposed) Changed?.Invoke();
        }
    }

    internal async Task CompleteAsync()
    {
        if (disposed || !CanRestart) return;
        Busy = true;
        State = PlayUpdateState.Installing;
        Changed?.Invoke();
        try
        {
            await client.CompleteAsync();
            if (State == PlayUpdateState.Installing) downloaded = false;
        }
        catch (PlayUpdateException)
        {
            if (!disposed) State = PlayUpdateState.InstallFailed;
        }
        finally
        {
            Busy = false;
            if (!disposed) Changed?.Invoke();
        }
    }

    private void OnStatusChanged(PlayInstallStatus status)
    {
        if (disposed) return;
        revision++;
        if (ApplyStatus(status)) Changed?.Invoke();
    }

    private bool ApplyStatus(PlayInstallStatus status)
    {
        switch (status)
        {
            case PlayInstallStatus.Downloading: available = false; downloaded = false; State = PlayUpdateState.Downloading; break;
            case PlayInstallStatus.Downloaded: available = false; downloaded = true; State = PlayUpdateState.Ready; break;
            case PlayInstallStatus.Installing: available = false; State = PlayUpdateState.Installing; break;
            case PlayInstallStatus.Installed: available = false; downloaded = false; State = PlayUpdateState.Idle; break;
            case PlayInstallStatus.Cancelled: downloaded = false; State = PlayUpdateState.Cancelled; break;
            case PlayInstallStatus.Failed:
                State = downloaded || State == PlayUpdateState.Installing ? PlayUpdateState.InstallFailed : PlayUpdateState.DownloadFailed;
                break;
            default: return false;
        }
        return true;
    }

    public void Dispose()
    {
        disposed = true;
        client.StatusChanged -= OnStatusChanged;
        client.Dispose();
        Changed = null;
    }
}
