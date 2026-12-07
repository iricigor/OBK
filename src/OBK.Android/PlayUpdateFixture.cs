#if DEBUG
namespace OBK.AndroidApp;

internal sealed class PlayUpdateFixture : IPlayUpdateClient
{
    private readonly string scenario;
    private PlayInstallStatus status;

    internal PlayUpdateFixture(string scenario)
    {
        if (scenario is not ("available" or "current" or "unavailable" or "failed" or "ready" or "download"))
            throw new ArgumentException("Unknown Play update verification scenario.", nameof(scenario));
        this.scenario = scenario;
        status = scenario == "ready" ? PlayInstallStatus.Downloaded : PlayInstallStatus.None;
    }

    public event Action<PlayInstallStatus>? StatusChanged;

    public Task<PlayUpdateInfo> CheckAsync()
    {
        if (scenario == "failed")
        {
            global::Android.Util.Log.Warn("OBK.Updates", "Simulated Play check failure (Debug verification).");
            throw new PlayUpdateException(unavailable: false);
        }
        return Task.FromResult(new PlayUpdateInfo(
            scenario == "current" ? PlayUpdateAvailability.NotAvailable : PlayUpdateAvailability.Available,
            scenario != "unavailable", status));
    }

    public Task<PlayConsentResult> StartFlexibleAsync()
    {
        if (scenario != "download") return Task.FromResult(PlayConsentResult.Cancelled);
        status = PlayInstallStatus.Downloaded;
        StatusChanged?.Invoke(status);
        return Task.FromResult(PlayConsentResult.Accepted);
    }

    public Task CompleteAsync()
    {
        status = PlayInstallStatus.Installed;
        StatusChanged?.Invoke(status);
        return Task.CompletedTask;
    }

    public void Dispose() => StatusChanged = null;
}
#endif
