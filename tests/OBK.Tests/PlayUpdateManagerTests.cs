using OBK.AndroidApp;
using Xunit;

namespace OBK.Tests;

public sealed class PlayUpdateManagerTests
{
    [Theory]
    [InlineData(PlayUpdateAvailability.NotAvailable, true, PlayUpdateState.Current)]
    [InlineData(PlayUpdateAvailability.Unknown, true, PlayUpdateState.Unavailable)]
    [InlineData(PlayUpdateAvailability.Available, false, PlayUpdateState.Unavailable)]
    internal async Task OnlyAnExplicitNoUpdateResponseIsCurrent(
        PlayUpdateAvailability availability, bool allowed, PlayUpdateState expected)
    {
        var client = new FakeClient { Info = new(availability, allowed, PlayInstallStatus.None) };
        using var updates = new PlayUpdateManager(client);
        await updates.CheckAsync();
        Assert.Equal(expected, updates.State);
        Assert.Equal(0, client.Starts);
        Assert.True(updates.CanCheck);
    }

    [Theory]
    [InlineData(PlayConsentResult.Cancelled, PlayUpdateState.Cancelled)]
    [InlineData(PlayConsentResult.Failed, PlayUpdateState.DownloadFailed)]
    [InlineData(PlayConsentResult.Accepted, PlayUpdateState.Downloading)]
    internal async Task ConsentOutcomesStayDistinct(PlayConsentResult consent, PlayUpdateState expected)
    {
        var client = new FakeClient { Consent = () => Task.FromResult(consent) };
        using var updates = new PlayUpdateManager(client);
        await updates.CheckAsync();
        Assert.Equal(1, client.Starts);
        Assert.Equal(expected, updates.State);
        Assert.False(updates.Busy);
        Assert.False(updates.CanRestart);
        Assert.Equal(consent != PlayConsentResult.Accepted, updates.CanCheck);
        Assert.Equal(consent != PlayConsentResult.Accepted, updates.HasAvailableUpdate);
    }

    [Fact]
    public async Task ReadingAndReopeningSettingsDoNotOwnTheDownloadOrInstallAutomatically()
    {
        var client = new FakeClient();
        using var updates = new PlayUpdateManager(client);
        await updates.CheckAsync();
        client.Emit(PlayInstallStatus.Downloading);
        Assert.False(updates.Busy);
        Assert.False(updates.CanCheck);
        client.Emit(PlayInstallStatus.Downloaded);
        Assert.True(updates.CanRestart);
        Assert.Equal(0, client.Completions);
        await updates.CompleteAsync();
        Assert.Equal(1, client.Completions);
        Assert.Equal(PlayUpdateState.Installing, updates.State);
        Assert.False(updates.CanRestart);
    }

    [Fact]
    public async Task FreshActivityRecoversDownloadedUpdateWithoutConsentOrAutomaticInstall()
    {
        var client = new FakeClient
        {
            Info = new(PlayUpdateAvailability.NotAvailable, false, PlayInstallStatus.Downloaded)
        };
        using var updates = new PlayUpdateManager(client);
        await updates.ResumeAsync();
        Assert.Equal(PlayUpdateState.Ready, updates.State);
        Assert.False(updates.HasAvailableUpdate);
        Assert.True(updates.CanRestart);
        Assert.Equal(0, client.Starts);
        Assert.Equal(0, client.Completions);
    }

    [Fact]
    public async Task ResumeDoesNotStartANewUpdateOrClaimTheAppIsCurrent()
    {
        var client = new FakeClient();
        using var updates = new PlayUpdateManager(client);
        await updates.ResumeAsync();
        Assert.Equal(PlayUpdateState.Idle, updates.State);
        Assert.True(updates.HasAvailableUpdate);
        Assert.Equal(0, client.Starts);
    }

    [Theory]
    [InlineData(PlayUpdateAvailability.NotAvailable, true, false)]
    [InlineData(PlayUpdateAvailability.Unknown, true, false)]
    [InlineData(PlayUpdateAvailability.Available, false, false)]
    [InlineData(PlayUpdateAvailability.Available, true, true)]
    internal async Task ResumeIndicatorsReflectConfirmedFlexibleEligibility(
        PlayUpdateAvailability availability, bool allowed, bool expected)
    {
        var client = new FakeClient();
        using var updates = new PlayUpdateManager(client);
        await updates.ResumeAsync();
        Assert.True(updates.HasAvailableUpdate);
        client.Info = new(availability, allowed, PlayInstallStatus.None);
        await updates.ResumeAsync();
        Assert.Equal(expected, updates.HasAvailableUpdate);
        Assert.Equal(0, client.Starts);
        Assert.Equal(0, client.Completions);
    }

    [Fact]
    public async Task FailedRecheckKeepsConfirmedAvailabilityButDoesNotInventIt()
    {
        var fail = false;
        var client = new FakeClient
        {
            Check = () => fail ? throw new PlayUpdateException(false) :
                Task.FromResult(new PlayUpdateInfo(PlayUpdateAvailability.Available, true, PlayInstallStatus.None))
        };
        using var updates = new PlayUpdateManager(client);
        fail = true;
        await updates.ResumeAsync();
        Assert.False(updates.HasAvailableUpdate);
        fail = false;
        await updates.ResumeAsync();
        fail = true;
        await updates.ResumeAsync();
        Assert.True(updates.HasAvailableUpdate);
        Assert.Equal(PlayUpdateState.CheckFailed, updates.State);
    }

    [Theory]
    [InlineData(PlayInstallStatus.Downloading)]
    [InlineData(PlayInstallStatus.Downloaded)]
    [InlineData(PlayInstallStatus.Installing)]
    [InlineData(PlayInstallStatus.Installed)]
    internal async Task DownloadAndInstallTransitionsClearAvailability(PlayInstallStatus status)
    {
        var client = new FakeClient();
        using var updates = new PlayUpdateManager(client);
        await updates.ResumeAsync();
        client.Emit(status);
        Assert.False(updates.HasAvailableUpdate);
        client.Info = new(PlayUpdateAvailability.Available, true, status);
        await updates.ResumeAsync();
        Assert.False(updates.HasAvailableUpdate);
    }

    [Fact]
    public async Task ResumeDoesNotKeepAnOldCurrentClaimWhenAnUpdateBecomesAvailable()
    {
        var client = new FakeClient { Info = new(PlayUpdateAvailability.NotAvailable, false, PlayInstallStatus.None) };
        using var updates = new PlayUpdateManager(client);
        await updates.CheckAsync();
        Assert.Equal(PlayUpdateState.Current, updates.State);
        client.Info = new(PlayUpdateAvailability.Available, true, PlayInstallStatus.None);
        await updates.ResumeAsync();
        Assert.Equal(PlayUpdateState.Idle, updates.State);
        Assert.Equal(0, client.Starts);
        Assert.True(updates.CanCheck);
    }

    [Fact]
    public async Task RetryQueriesPlayAgainAfterDeclinedConsent()
    {
        var client = new FakeClient { Consent = () => Task.FromResult(PlayConsentResult.Cancelled) };
        using var updates = new PlayUpdateManager(client);
        await updates.CheckAsync();
        await updates.ResumeAsync();
        Assert.Equal(PlayUpdateState.Cancelled, updates.State);
        Assert.True(updates.HasAvailableUpdate);
        await updates.CheckAsync();
        Assert.Equal(3, client.Checks);
        Assert.Equal(2, client.Starts);
    }

    [Theory]
    [InlineData(false, PlayUpdateState.CheckFailed)]
    [InlineData(true, PlayUpdateState.Unavailable)]
    internal async Task CheckFailuresAreNotCurrent(bool unavailable, PlayUpdateState expected)
    {
        var client = new FakeClient { Check = () => throw new PlayUpdateException(unavailable) };
        using var updates = new PlayUpdateManager(client);
        await updates.CheckAsync();
        Assert.Equal(expected, updates.State);
        Assert.True(updates.CanCheck);
        Assert.Equal(0, client.Starts);
    }

    [Fact]
    public async Task DownloadFailureCanBeRetriedAndIsNotCancellation()
    {
        var client = new FakeClient();
        using var updates = new PlayUpdateManager(client);
        await updates.CheckAsync();
        client.Emit(PlayInstallStatus.Failed);
        Assert.Equal(PlayUpdateState.DownloadFailed, updates.State);
        Assert.True(updates.CanCheck);
        await updates.CheckAsync();
        Assert.Equal(2, client.Starts);
    }

    [Theory]
    [InlineData(PlayInstallStatus.Failed)]
    [InlineData(PlayInstallStatus.Cancelled)]
    internal async Task TerminalSnapshotDoesNotPreventFreshConsentOnRetry(PlayInstallStatus status)
    {
        var client = new FakeClient { Info = new(PlayUpdateAvailability.Available, true, status) };
        using var updates = new PlayUpdateManager(client);
        await updates.ResumeAsync();
        await updates.CheckAsync();
        Assert.Equal(1, client.Starts);
        Assert.Equal(PlayUpdateState.Downloading, updates.State);
    }

    [Fact]
    public async Task ResumeClearsAPendingPromptWhenPlayNoLongerHasTheDownload()
    {
        var client = new FakeClient();
        using var updates = new PlayUpdateManager(client);
        client.Emit(PlayInstallStatus.Downloaded);
        await updates.ResumeAsync();
        Assert.False(updates.CanRestart);
        Assert.True(updates.CanCheck);
        Assert.NotEqual(PlayUpdateState.Current, updates.State);
    }

    [Fact]
    public async Task FailedCompletionKeepsRestartAvailableForRetry()
    {
        var client = new FakeClient { Complete = () => throw new PlayUpdateException(false) };
        using var updates = new PlayUpdateManager(client);
        client.Emit(PlayInstallStatus.Downloaded);
        await updates.CompleteAsync();
        Assert.Equal(PlayUpdateState.InstallFailed, updates.State);
        Assert.True(updates.CanRestart);
        Assert.False(updates.CanCheck);
        client.Complete = () => Task.CompletedTask;
        await updates.CompleteAsync();
        Assert.Equal(2, client.Completions);
    }

    [Fact]
    public async Task FastDownloadIsNotOverwrittenByLateConsentResult()
    {
        var consent = new TaskCompletionSource<PlayConsentResult>();
        var client = new FakeClient { Consent = () => consent.Task };
        using var updates = new PlayUpdateManager(client);
        var check = updates.CheckAsync();
        await updates.CheckAsync();
        await updates.ResumeAsync();
        client.Emit(PlayInstallStatus.Downloaded);
        consent.SetResult(PlayConsentResult.Accepted);
        await check;
        Assert.Equal(1, client.Checks);
        Assert.Equal(1, client.Starts);
        Assert.Equal(PlayUpdateState.Ready, updates.State);
        Assert.False(updates.HasAvailableUpdate);
        Assert.True(updates.CanRestart);
    }

    [Fact]
    public async Task StaleResumeResultCannotOverwriteDownloadCompletion()
    {
        var info = new TaskCompletionSource<PlayUpdateInfo>();
        var client = new FakeClient { Check = () => info.Task };
        using var updates = new PlayUpdateManager(client);
        var resume = updates.ResumeAsync();
        client.Emit(PlayInstallStatus.Downloaded);
        info.SetResult(new(PlayUpdateAvailability.Available, true, PlayInstallStatus.Downloading));
        await resume;
        Assert.Equal(PlayUpdateState.Ready, updates.State);
        Assert.False(updates.HasAvailableUpdate);
        Assert.True(updates.CanRestart);
    }

    [Fact]
    public async Task DisposedActivityDoesNotPublishLateResults()
    {
        var info = new TaskCompletionSource<PlayUpdateInfo>();
        var client = new FakeClient { Check = () => info.Task };
        var updates = new PlayUpdateManager(client);
        var notifications = 0;
        updates.Changed += () => notifications++;
        var resume = updates.ResumeAsync();
        updates.Dispose();
        var before = notifications;
        client.Emit(PlayInstallStatus.Downloaded);
        info.SetResult(new(PlayUpdateAvailability.Available, true, PlayInstallStatus.Downloaded));
        await resume;
        Assert.True(client.Disposed);
        Assert.Equal(before, notifications);
        Assert.False(updates.CanRestart);
        Assert.False(updates.HasAvailableUpdate);
    }

    private sealed class FakeClient : IPlayUpdateClient
    {
        public event Action<PlayInstallStatus>? StatusChanged;
        internal PlayUpdateInfo Info { get; set; } = new(PlayUpdateAvailability.Available, true, PlayInstallStatus.None);
        internal Func<Task<PlayUpdateInfo>>? Check { get; init; }
        internal Func<Task<PlayConsentResult>> Consent { get; init; } = () => Task.FromResult(PlayConsentResult.Accepted);
        internal Func<Task> Complete { get; set; } = () => Task.CompletedTask;
        internal int Checks { get; private set; }
        internal int Starts { get; private set; }
        internal int Completions { get; private set; }
        internal bool Disposed { get; private set; }
        internal void Emit(PlayInstallStatus status) => StatusChanged?.Invoke(status);
        public Task<PlayUpdateInfo> CheckAsync() { Checks++; return Check?.Invoke() ?? Task.FromResult(Info); }
        public Task<PlayConsentResult> StartFlexibleAsync() { Starts++; return Consent(); }
        public Task CompleteAsync() { Completions++; return Complete(); }
        public void Dispose() => Disposed = true;
    }
}
