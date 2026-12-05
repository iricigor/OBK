#if DEBUG
using OBK.Core;
using System.Text.Json;

namespace OBK.AndroidApp;

internal static class VerificationData
{
    public static async Task PrepareAsync(LocalStore store, AndroidDataProtection protection, string directory)
    {
        var value = "Fictional attachment content."u8.ToArray();
        var encrypted = protection.Protect(value);
        var another = protection.Protect(value);
        if (encrypted.SequenceEqual(another)) throw new ObkException("Verification failed: encryption reused its nonce.");
        encrypted[^1] ^= 1;
        var rejected = false;
        try { protection.Unprotect(encrypted); }
        catch (ObkException) { rejected = true; }
        if (!rejected) throw new ObkException("Verification failed: modified ciphertext was accepted.");

        const string url = "https://fictional-school.example";
        var year = SchoolYear.Current();
        var attachment = new Attachment { Id = "sample-note", Name = "trip-details.txt" };
        foreach (var user in new[] { "anna", "tomas" })
        {
            if (store.LoadArchive(url, user, year) is { } existing)
            {
                AddListSamples(existing.Folders["received"], year);
                store.SaveArchive(url, user, year, "Fictional school", existing.Folders);
                continue;
            }
            store.SaveAccount(url, user, user == "anna" ? "Anna" : "Tomas", "Fictional school");
            var folders = Folders.Empty();
            folders["received"].Add(new Message
            {
                Id = "sample-trip",
                Title = user == "anna" ? "School trip: Friday arrangements" : "Next week's class meeting",
                Text = "<p>This is <strong>fictional sample data</strong> for the Android reader.</p>" +
                    "<p>Meet at the school entrance at 08:15. Bring lunch and a water bottle.</p>" +
                    "<p>Details: <a href=\"https://example.com\">example.com</a></p>",
                SentDate = new DateTimeOffset(year.StartYear, 11, 20, 8, 0, 0, TimeSpan.Zero).ToString("O"),
                Sender = JsonSerializer.SerializeToElement(new { Name = "Eva Novak" }),
                Attachments = [attachment]
            });
            folders["noticeboard"].Add(new Message
            {
                Id = "sample-notice", Title = "School library opening hours",
                Text = "<p>The library is open after classes. This notice is fictional.</p>",
                SentDate = new DateTimeOffset(year.StartYear, 11, 19, 8, 0, 0, TimeSpan.Zero).ToString("O"),
                Sender = JsonSerializer.SerializeToElement(new { Name = "School library" }), Attachments = []
            });
            await store.SaveAttachmentAsync(url, user, attachment, new MemoryStream(value), value.Length, "text/plain");
            AddListSamples(folders["received"], year);
            store.SaveArchive(url, user, year, "Fictional school", folders);
        }
        var copy = store.ExportAttachment(url, "anna", attachment.Id, Path.Combine(directory, "verification.txt"));
        if (!File.ReadAllBytes(copy).SequenceEqual(value))
            throw new ObkException("Verification failed: attachment content did not round-trip.");
        File.Delete(copy);
        store.SaveAccount(url, "anna", "Anna", "Fictional school");
        OBK.Verification.MarksFixture.Prepare(store, store.KnownLogins(),
            Platform.CurrentActivity?.Intent?.GetBooleanExtra("obk_verification_calculated_average", false) == true);
        if (Platform.CurrentActivity?.Intent?.GetBooleanExtra("obk_verification_guide", false) == true)
            PrepareGuideFolders(store, year);
        if (Platform.CurrentActivity?.Intent?.GetBooleanExtra("obk_verification_saved_password", false) == true)
            store.RememberPassword(url, "anna", "fictional-password");
        if (Platform.CurrentActivity?.Intent?.GetBooleanExtra("obk_verification_new_message", false) == true)
        {
            // Simulates a message arriving in a later refresh, after opened-state tracking began.
            store.OpenedMessages(url, "tomas", store.LoadArchive(url, "tomas", year)!.Folders.Values.SelectMany(f => f).Select(m => m.Id));
            var archive = store.LoadArchive(url, "tomas", year)!;
            archive.Folders["received"].Add(new Message
            {
                Id = $"sample-new-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}", Title = "After-school club arrangements",
                Text = "<p>Fictional new message for verification.</p>", SentDate = DateTimeOffset.Now.ToString("O"),
                Sender = JsonSerializer.SerializeToElement(new { Name = "Petra Svoboda" }), Attachments = []
            });
            store.SaveArchive(url, "tomas", year, "Fictional school", archive.Folders);
        }
        if (Platform.CurrentActivity?.Intent?.GetBooleanExtra("obk_verification_translation", false) == true)
        {
            var archive = store.LoadArchive(url, "anna", year)!;
            if (!archive.Folders["received"].Any(message => message.Id == "translation-long"))
            {
                archive.Folders["received"].Add(new Message
                {
                    Id = "translation-long", Title = "Fictional long translation sample",
                    Text = string.Concat(Enumerable.Repeat("<p>Příští výlet: voda &amp; oběd. Toto je fiktivní ukázková zpráva, nikoli školní data.</p>", 20)),
                    SentDate = DateTimeOffset.Now.ToString("O"),
                    Sender = JsonSerializer.SerializeToElement(new { Name = "Fictional teacher" }), Attachments = []
                });
                store.SaveArchive(url, "anna", year, "Fictional school", archive.Folders);
            }
        }
        global::Android.Util.Log.Info("OBK.Verify", "Keystore nonce/tamper checks and encrypted archive/attachment round-trip passed.");
    }

    private static void PrepareGuideFolders(LocalStore store, SchoolYear year)
    {
        foreach (var owner in store.KnownLogins())
        {
            var archive = store.LoadArchive(owner.Url, owner.Username, year)!;
            var sent = archive.Folders["sent"];
            if (sent.Any(message => message.Id == "guide-reply")) continue;
            var date = new DateTimeOffset(year.StartYear, 11, 18, 9, 0, 0, TimeSpan.Zero);
            sent.Add(new Message
            {
                Id = "guide-reply", Title = "Re: School trip: Friday arrangements",
                Text = "<p>Thank you for the arrangements. This is a fictional reply.</p>",
                SentDate = date.ToString("O"), RelevantName = "Eva Novak",
                Sender = JsonSerializer.SerializeToElement(new { Name = "Parent" }), Attachments = []
            });
            sent.Add(new Message
            {
                Id = "guide-excuse", Title = $"Excuse: {owner.ChildName}, example class",
                Text = "<p>Please excuse this fictional pupil's absence.</p>",
                SentDate = date.AddDays(-1).ToString("O"), RelevantName = "Eva Novak",
                Sender = JsonSerializer.SerializeToElement(new { Name = "Parent" }), Attachments = [],
                Extra = new() { ["Type"] = JsonSerializer.SerializeToElement("OMLUVENKA") }
            });
            store.SaveArchive(owner.Url, owner.Username, year, "Fictional school", archive.Folders);
        }
    }

    private static void AddListSamples(List<Message> messages, SchoolYear year)
    {
        foreach (var index in Enumerable.Range(1, 2))
        {
            var id = $"sample-list-{index}";
            if (messages.Any(message => message.Id == id)) continue;
            messages.Add(new Message
            {
                Id = id,
                Title = index == 1 ? "Class meeting: arrangements and questions for the next school term" : "Library hours",
                Text = "<p>Fictional content for message-list verification.</p>",
                SentDate = new DateTimeOffset(year.StartYear, 11, 20 - index, 9, 30, 0, TimeSpan.Zero).ToString("O"),
                Sender = JsonSerializer.SerializeToElement(new { Name = index == 1 ? "Fictional school administration and class teachers" : "School library" }),
                Attachments = []
            });
        }
    }
}
#endif
