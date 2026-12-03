using OBK.Core.Localization;

namespace OBK.Core;

/// <summary>Authenticates immediately, but serializes transfers in submission order, including after a failure.</summary>
public sealed class InitialDownloadQueue
{
    private readonly object gate = new();
    private readonly List<InitialDownload> pending = [];
    private readonly List<string> failures = [];
    private Task tail = Task.CompletedTask;
    private InitialDownload? last;
    public event Action? Changed;

    public bool Busy { get { lock (gate) return pending.Count > 0; } }
    public InitialDownload? Current { get { lock (gate) return pending.FirstOrDefault() ?? last; } }
    public bool HasFailures { get { lock (gate) return failures.Count > 0; } }

    public string Status
    {
        get
        {
            lock (gate)
            {
                var active = pending.FirstOrDefault() ?? last;
                if (active is null) return "";
                var status = pending.Count == 0 ? (failures.Count == 0 ? active.State.Status : "") : active.State.Phase switch
                {
                    InitialDownloadPhase.Authentication => Localized.Format(SharedStrings.DownloadSigningInFor, Label(active)),
                    InitialDownloadPhase.Waiting or InitialDownloadPhase.Messages => Localized.Format(SharedStrings.DownloadMessagesFor, Label(active)),
                    InitialDownloadPhase.Attachments => Localized.Format(SharedStrings.DownloadAttachmentsFor, Label(active)),
                    _ => active.State.Status
                };
                if (pending.Skip(1).FirstOrDefault() is { State.Authenticated: true } next)
                    status = Localized.Format(SharedStrings.DownloadNext, status, Label(next));
                return string.Join(Environment.NewLine, new[] { status }.Concat(failures).Where(text => text.Length > 0));
            }
        }
    }

    public string Details => string.Join(Environment.NewLine, Status, Current?.State.Details ?? "");

    public async Task RunAsync(InitialDownload download, Func<Task> authenticate, Func<Task> transfer,
        Func<Task> accepted)
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task previous;
        lock (gate)
        {
            if (pending.Any(item => item.Account.Url == download.Account.Url &&
                item.Account.Username == download.Account.Username))
                throw new ObkException(Localized.Format(SharedStrings.DownloadAlreadyPending, Label(download)));
            if (pending.Count == 0) failures.Clear();
            previous = tail;
            tail = Task.WhenAll(previous, finished.Task);
            pending.Add(download);
        }
        download.Changed += OnChanged;
        OnChanged();
        try
        {
            await authenticate();
            await accepted();
            await previous;
            await transfer();
        }
        catch (Exception error) when (error is ObkException or IOException or UnauthorizedAccessException)
        {
            lock (gate) failures.Add(Localized.Format(SharedStrings.ErrorInContext, Label(download), error.Message));
            throw;
        }
        finally
        {
            download.ReleaseAuthentication();
            download.Changed -= OnChanged;
            lock (gate)
            {
                pending.Remove(download);
                last = download;
            }
            OnChanged();
            finished.SetResult();
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            if (pending.Count > 0) throw new ObkException(SharedStrings.DownloadWait);
            last = null;
            failures.Clear();
        }
        OnChanged();
    }

    private void OnChanged() => Changed?.Invoke();
    private static string Label(InitialDownload download) =>
        download.Account.ChildName ?? download.Account.SchoolName ?? download.Account.Username;
}
