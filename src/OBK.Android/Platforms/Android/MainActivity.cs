using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Google.Android.Material.Snackbar;
using OBK.AndroidApp.Localization;

namespace OBK.AndroidApp;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation |
        ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize |
        ConfigChanges.Density)]
public sealed class MainActivity : MauiAppCompatActivity
{
    private const string HandledNotificationState = "obk_handled_notification";
    private string? handledNotification;
    private Snackbar? updatePrompt;
    private bool resumed;
    internal PlayUpdateManager Updates { get; private set; } = null!;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        handledNotification = savedInstanceState?.GetString(HandledNotificationState);
        if (savedInstanceState is null || (Intent?.DataString ?? CheckNotifier.OpenInboxAction) != handledNotification)
            RequestNotification(Intent);
        base.OnCreate(savedInstanceState);
        IPlayUpdateClient client;
#if DEBUG
        client = Intent?.GetBooleanExtra("obk_verification", false) == true &&
            Intent.GetStringExtra("obk_verification_updates") is { } scenario
            ? new PlayUpdateFixture(scenario) : new PlayUpdateClient(this);
#else
        client = new PlayUpdateClient(this);
#endif
        Updates = new PlayUpdateManager(client);
        Updates.Changed += OnUpdatesChanged;
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        outState.PutString(HandledNotificationState, handledNotification);
        base.OnSaveInstanceState(outState);
    }

    protected override async void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        if (Microsoft.Maui.Controls.Application.Current is not App app || !RequestNotification(intent)) return;
        Intent = intent;
        await app.ShowRequestedNotificationAsync();
    }

    // A check notification was tapped; reopening OBK from Recents repeats its intent and is ignored.
    private static bool OpensInbox(Intent? intent) => intent?.Action == CheckNotifier.OpenInboxAction &&
        !intent.Flags.HasFlag(ActivityFlags.LaunchedFromHistory);

    private bool RequestNotification(Intent? intent)
    {
        if (!OpensInbox(intent) || Destination(intent!) is not { } destination) return false;
        handledNotification = intent!.DataString ?? CheckNotifier.OpenInboxAction;
        App.RequestNotification(destination);
        return true;
    }

    private static NotificationDestination? Destination(Intent intent)
    {
        try
        {
            return NotificationDestination.FromPayload(intent.GetStringArrayExtra(CheckNotifier.AccountsExtra),
                intent.GetStringExtra(CheckNotifier.FolderExtra));
        }
        catch (InvalidDataException)
        {
            global::Android.Util.Log.Warn(ScheduledCheck.LogTag, "A notification had an invalid destination; ignoring its navigation request.");
            return null;
        }
    }

    protected override async void OnResume()
    {
        base.OnResume();
        resumed = true;
        await Updates.ResumeAsync();
    }

    internal void ShowUpdatePrompt()
    {
        updatePrompt?.Dismiss();
        updatePrompt?.Dispose();
        updatePrompt = null;
        if (!resumed || !Updates.CanRestart || FindViewById(global::Android.Resource.Id.Content) is not { } root) return;
        updatePrompt = Snackbar.Make(root, PlayUpdateClient.Text(Updates.State), Snackbar.LengthIndefinite)
            .SetAction(AppStrings.UpdateInstall, async _ => await Updates.CompleteAsync());
        updatePrompt.SetTextMaxLines(5);
        updatePrompt.SetMaxInlineActionWidth(1);
        updatePrompt.Show();
    }

    private void OnUpdatesChanged()
    {
        (Microsoft.Maui.Controls.Application.Current as App)?.UpdateAvailabilityIndicator();
        ShowUpdatePrompt();
    }

    protected override void OnPause()
    {
        resumed = false;
        updatePrompt?.Dismiss();
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        Updates.Changed -= OnUpdatesChanged;
        Updates.Dispose();
        updatePrompt?.Dismiss();
        updatePrompt?.Dispose();
        base.OnDestroy();
    }
}
