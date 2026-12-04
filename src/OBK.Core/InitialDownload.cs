using OBK.Core.Localization;

namespace OBK.Core;

public enum InitialDownloadPhase { Authentication, Waiting, Messages, Attachments, Complete }

public sealed record AttachmentDownloadProgress(int Completed, int Total, string? FileName = null);

public sealed record InitialDownloadState(InitialDownloadPhase Phase, string? Detail = null,
    int CompletedAttachments = 0, int TotalAttachments = 0, bool AttachmentsStarted = false, string? Error = null)
{
    public bool Authenticated => Phase != InitialDownloadPhase.Authentication;
    public bool MessagesReady => Phase is InitialDownloadPhase.Attachments or InitialDownloadPhase.Complete;
    public bool Running => Phase != InitialDownloadPhase.Complete && Error is null;
    public bool CanContinueInBackground => Running && MessagesReady && AttachmentsStarted &&
        CompletedAttachments < TotalAttachments;
    public double Fraction => TotalAttachments == 0 ? 0 : (double)CompletedAttachments / TotalAttachments;
    public string AttachmentCount => MessagesReady ? Localized.Format(SharedStrings.DownloadAttachmentCount,
        CompletedAttachments, TotalAttachments) : "";
    public string Status => Error is not null ? Localized.Format(Phase switch
    {
        InitialDownloadPhase.Authentication => SharedStrings.DownloadAuthenticationFailed,
        InitialDownloadPhase.Messages => SharedStrings.DownloadMessagesFailed,
        InitialDownloadPhase.Complete => SharedStrings.DownloadIncomplete,
        _ => SharedStrings.DownloadAttachmentsFailed
    }, Error) : Phase switch
    {
        InitialDownloadPhase.Authentication => SharedStrings.DownloadSigningIn,
        InitialDownloadPhase.Waiting => SharedStrings.DownloadWaiting,
        InitialDownloadPhase.Messages => Detail ?? SharedStrings.DownloadMessages,
        InitialDownloadPhase.Attachments => Detail is null ? SharedStrings.DownloadAttachments :
            Localized.Format(SharedStrings.DownloadAttachmentFile, Detail),
        _ => SharedStrings.DownloadComplete
    };
    public string Details => Localized.Format(SharedStrings.DownloadDetailsText, AttachmentCount, Status,
        Running ? SharedStrings.DownloadBackgroundLimit : "");
}

/// <summary>
/// Sign-in validates credentials before waiting for a turn to download messages and attachments.
/// The caller owns the task even after the sign-in screen closes.
/// </summary>
public sealed class InitialDownload(Login account, SchoolYear year)
{
    private InitialDownloadState state = new(InitialDownloadPhase.Authentication);
    private int started;
    private int transferring;
    private string? token;
    public Login Account { get; private set; } = account with { Password = null };
    public SchoolYear Year { get; } = year;
    public InitialDownloadState State => Volatile.Read(ref state);
    public event Action? Changed;
    internal void ReleaseAuthentication() => token = null;

    private void Publish(InitialDownloadState value)
    {
        Volatile.Write(ref state, value);
        Changed?.Invoke();
    }

    public async Task RunAsync(KomensClient client, LocalStore store, string password, bool remember,
        bool fullRefresh = false)
    {
        await AuthenticateAsync(client, store, password, remember);
        await TransferAsync(client, store, fullRefresh);
    }

    public async Task AuthenticateAsync(KomensClient client, LocalStore store, string password, bool remember,
        bool makeCurrent = true)
    {
        if (Interlocked.Exchange(ref started, 1) != 0)
            throw new InvalidOperationException("An initial download can only be started once.");
        Publish(State);
        try
        {
            token = await client.SignInAsync(Account.Username, password);
            lock (store)
                store.SaveLogin(Account.Url, Account.Username, password, remember, Account.ChildName, Account.SchoolName,
                    makeCurrent);
            Publish(new(InitialDownloadPhase.Waiting));
        }
        catch (Exception error) when (error is ObkException or IOException or UnauthorizedAccessException)
        {
            token = null;
            Publish(State with { Error = error.Message });
            if (error is ObkException) throw;
            throw new ObkException(error.Message, error);
        }
    }

    public async Task TransferAsync(KomensClient client, LocalStore store, bool fullRefresh = false,
        bool makeCurrent = true)
    {
        if (token is not { } accessToken || Interlocked.Exchange(ref transferring, 1) != 0)
            throw new InvalidOperationException("Authenticate the download once before transferring.");
        var messagesComplete = false;
        try
        {
            Publish(new(InitialDownloadPhase.Messages));
            await client.RefreshAccountAsync(accessToken, store, Account.Username, async () =>
            {
                Publish(new(InitialDownloadPhase.Messages));
                var schoolName = await client.SchoolNameAsync(accessToken);
                var cached = fullRefresh ? null : store.LoadArchive(Account.Url, Account.Username, Year);
                var folders = await client.FetchYearAsync(accessToken, Year, cached?.Folders,
                    new CallbackProgress<string>(text => Publish(State with { Detail = text })));
                foreach (var attachment in folders.Values.SelectMany(messages => messages).SelectMany(message => message.Attachments))
                {
                    _ = attachment.Identifier;
                    _ = attachment.SafeName;
                }
                store.SaveArchive(Account.Url, Account.Username, Year, schoolName, folders);
                Account = Account with { SchoolName = Account.SchoolName ?? schoolName };
                lock (store)
                    store.SaveAccount(Account.Url, Account.Username, Account.ChildName, Account.SchoolName, makeCurrent);
                Publish(new(InitialDownloadPhase.Attachments));
                await client.DownloadAttachmentsAsync(accessToken, folders, store, Account.Username,
                    attachmentProgress: new CallbackProgress<AttachmentDownloadProgress>(progress =>
                        Publish(State with
                        {
                            CompletedAttachments = progress.Completed,
                            TotalAttachments = progress.Total,
                            Detail = progress.FileName,
                            AttachmentsStarted = State.AttachmentsStarted || progress.FileName is not null
                        })));
                messagesComplete = true;
            }, new CallbackProgress<string>(text => Publish(State with { Detail = text })));
            Publish(State with { Phase = InitialDownloadPhase.Complete, Detail = null });
        }
        catch (Exception error) when (error is ObkException or IOException or UnauthorizedAccessException)
        {
            Publish(State with
            {
                Phase = messagesComplete ? InitialDownloadPhase.Complete : State.Phase,
                Error = error.Message
            });
            if (error is ObkException) throw;
            throw new ObkException(error.Message, error);
        }
        finally { token = null; }
    }

    private sealed class CallbackProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
