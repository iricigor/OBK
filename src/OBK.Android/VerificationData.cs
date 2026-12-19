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
        var absences = Platform.CurrentActivity?.Intent?.GetBooleanExtra("obk_verification_absences", false) == true;
        var events = Platform.CurrentActivity?.Intent?.GetBooleanExtra("obk_verification_events", false) == true;
        if (absences || events)
        {
            foreach (var owner in store.KnownLogins())
            {
                // Only Anna's class takes part, so Tomas's chips show events his school merely lists.
                using var client = new KomensClient(owner.Url, new SchoolRecordsHandler(absences, events, owner.Username == "anna"));
                await client.RefreshAccountAsync("fictional-token", store, owner.Username, () => Task.CompletedTask);
                if (absences && store.LoadAbsences(owner.Url, owner.Username)?.Snapshot?.Subjects.Count != 3)
                    throw new ObkException("Verification failed: absence fixture was not saved.");
                if (events && store.LoadEvents(owner.Url, owner.Username)?.Snapshot?.Events.Count != 4)
                    throw new ObkException("Verification failed: event fixture was not saved.");
            }
        }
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
        if (Platform.CurrentActivity?.Intent?.GetBooleanExtra("obk_verification_previews", false) == true)
            await PreparePreviewsAsync(store, url, year);
        if (Platform.CurrentActivity?.Intent?.GetBooleanExtra("obk_verification_pdfs", false) == true)
            await PreparePdfsAsync(store, url, year);
        global::Android.Util.Log.Info("OBK.Verify", "Keystore nonce/tamper checks and encrypted archive/attachment round-trip passed.");
    }

    private sealed class SchoolRecordsHandler(bool absences, bool events, bool concerning) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var modules = new List<object> { new { Module = "Marks", Rights = new[] { "ShowMarks" } } };
            if (absences) modules.Add(new { Module = "Absence", Rights = new[] { "ShowAbsencePercentage" } });
            if (events) modules.Add(new { Module = "Events", Rights = new[] { "ShowEvents" } });
            var payload = request.RequestUri!.AbsolutePath switch
            {
                "/api/3/user" => JsonSerializer.Serialize(new { EnabledModules = modules }),
                "/api/3/marks" => """{"Subjects":[]}""",
                "/api/3/absence/student" when absences => """
                    {"Absences":[
                    {"Date":"2026-11-27T00:00:00+01:00","Unsolved":0,"Ok":2,"Missed":0,"Late":1,"Soon":0,"School":0,"DistanceTeaching":0},
                    {"Date":"2026-11-20T00:00:00+01:00","Unsolved":1,"Ok":0,"Missed":0,"Late":0,"Soon":0,"School":0,"DistanceTeaching":0},
                    {"Date":"2026-10-12T00:00:00+01:00","Unsolved":0,"Ok":1,"Missed":0,"Late":0,"Soon":0,"School":0,"DistanceTeaching":0}],
                    "AbsencesPerSubject":[
                    {"SubjectName":"Mathematics","LessonsCount":18,"Base":2,"Late":1,"Soon":0,"School":0,"DistanceTeaching":0},
                    {"SubjectName":"History","LessonsCount":22,"Base":1,"Late":0,"Soon":0,"School":0,"DistanceTeaching":0},
                    {"SubjectName":"Science","LessonsCount":12,"Base":0,"Late":0,"Soon":0,"School":0,"DistanceTeaching":0}]}
                    """,
                "/api/3/events" when events =>
                    JsonSerializer.Serialize(OBK.Verification.InitialDownloadFixture.Events(DateTime.Today, concerning: false)),
                "/api/3/events/my" when events => concerning
                    ? JsonSerializer.Serialize(OBK.Verification.InitialDownloadFixture.Events(DateTime.Today, concerning: true))
                    : """{"Events":[]}""",
                _ => throw new InvalidOperationException("Unexpected school record fixture request.")
            };
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json")
            });
        }
    }

    private static async Task PreparePdfsAsync(LocalStore store, string url, SchoolYear year)
    {
        var files = new[]
        {
            new Attachment { Id = "pdf-long", Name = "Fictional 40 pages.pdf" },
            new Attachment { Id = "pdf-protected", Name = "Password protected.pdf" },
            new Attachment { Id = "pdf-corrupt", Name = "Damaged.pdf" },
            new Attachment { Id = "pdf-pending", Name = "Pending.pdf" }
        };
        var payloads = new[] { OBK.Verification.PdfFixture.Create(40),
            OBK.Verification.PdfFixture.Create(passwordProtected: true), "Not a PDF."u8.ToArray() };
        for (var index = 0; index < payloads.Length; index++)
            await store.SaveAttachmentAsync(url, "anna", files[index], new MemoryStream(payloads[index]));
        var owner = new Login(url, "anna");
        if (PdfPreviewDecoder.IsSupported)
        {
            var previewDirectory = Path.Combine(FileSystem.CacheDirectory, "attachment-view");
            var before = Directory.GetFiles(previewDirectory).OrderBy(path => path).ToArray();
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var pages = await PdfPreviewDecoder.DescribeAsync(store, owner, files[0], CancellationToken.None);
                if (pages.Length != 40) throw new ObkException("PDF fixture page count failed.");
                var rendered = await PdfPreviewDecoder.RenderAsync(store, owner, files[0], [0, 39], 256, CancellationToken.None);
                if (rendered.Count != 2) throw new ObkException("PDF fixture page rendering failed.");
                foreach (var bytes in rendered.Values)
                {
                    using var bounds = new global::Android.Graphics.BitmapFactory.Options { InJustDecodeBounds = true };
                    using var bitmap = global::Android.Graphics.BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, bounds);
                    if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0 || bounds.OutWidth > 256 || bounds.OutHeight > 256)
                        throw new ObkException("PDF fixture exceeded its native decoded-pixel bound.");
                }
            }
            foreach (var file in files.Skip(1).Take(2))
            {
                var rejected = false;
                try { await PdfPreviewDecoder.DescribeAsync(store, owner, file, CancellationToken.None); }
                catch (Exception error) when (error is Java.IO.IOException or Java.Lang.SecurityException) { rejected = true; }
                if (!rejected) throw new ObkException("PDF fixture accepted a protected/corrupt PDF.");
            }
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try
            {
                await PdfPreviewDecoder.DescribeAsync(store, owner, files[0], cancelled.Token);
                throw new ObkException("PDF fixture ignored cancellation.");
            }
            catch (OperationCanceledException) { }
            if ((await PdfPreviewDecoder.DescribeAsync(store, owner, files[0], CancellationToken.None)).Length != 40)
                throw new ObkException("PDF fixture failed after cancellation or invalid input.");
            if (!before.SequenceEqual(Directory.GetFiles(previewDirectory).OrderBy(path => path)))
                throw new ObkException("PDF fixture created a preview file.");
            global::Android.Util.Log.Info("OBK.Verify", "PDF native memory-only rendering: repeated first/last page bounds, cancellation, protected/corrupt rejection passed.");
        }
        else
        {
            var rejected = false;
            try { await PdfPreviewDecoder.DescribeAsync(store, owner, files[0], CancellationToken.None); }
            catch (ObkException) { rejected = true; }
            if (!rejected) throw new ObkException("PDF fixture enabled previews on Android 10.");
            global::Android.Util.Log.Info("OBK.Verify", "PDF decoder disabled on Android 10.");
        }
        var archive = store.LoadArchive(url, "anna", year)!;
        archive.Folders["received"].RemoveAll(message => message.Id == "preview-pdfs");
        archive.Folders["received"].Add(new Message
        {
            Id = "preview-pdfs", Title = "Fictional PDF attachments",
            Text = "<p>PDFs appear below this message. Only fictional generated documents are used.</p>",
            SentDate = DateTimeOffset.Now.ToString("O"), Attachments = files.ToList()
        });
        store.SaveArchive(url, "anna", year, "Fictional school", archive.Folders);
    }

    private static async Task PreparePreviewsAsync(LocalStore store, string url, SchoolYear year)
    {
        byte[] ImageBytes(int width, int height, bool jpeg)
        {
            using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(width, height,
                global::Android.Graphics.Bitmap.Config.Argb8888!)!;
            bitmap.EraseColor(new global::Android.Graphics.Color(35, 155, 190, jpeg ? 255 : 160));
            using var output = new MemoryStream();
            if (!bitmap.Compress(jpeg ? global::Android.Graphics.Bitmap.CompressFormat.Jpeg! :
                global::Android.Graphics.Bitmap.CompressFormat.Png!, 90, output))
                throw new ObkException("Preview fixture encoding failed.");
            return output.ToArray();
        }
        var files = new[]
        {
            new Attachment { Id = "preview-landscape", Name = "Landscape.PNG" },
            new Attachment { Id = "preview-portrait", Name = "Portrait.jpg" },
            new Attachment { Id = "preview-corrupt", Name = "Damaged.png" },
            new Attachment { Id = "preview-pending", Name = "Pending.png" }
        };
        var payloads = new[] { ImageBytes(3000, 1500, false), ImageBytes(600, 900, true), "Not an image."u8.ToArray() };
        for (var index = 0; index < payloads.Length; index++)
            await store.SaveAttachmentAsync(url, "anna", files[index], new MemoryStream(payloads[index]));
        var login = new Login(url, "anna");
        foreach (var file in files.Take(2))
        {
            var bytes = await AttachmentPreviewDecoder.LoadAsync(store, login, file, 256, CancellationToken.None);
            using var bounds = new global::Android.Graphics.BitmapFactory.Options { InJustDecodeBounds = true };
            using var bitmap = global::Android.Graphics.BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, bounds);
            if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0 || bounds.OutWidth > 256 || bounds.OutHeight > 256)
                throw new ObkException("Preview fixture exceeded its native decoded-pixel bound.");
        }
        try
        {
            await AttachmentPreviewDecoder.LoadAsync(store, login, files[2], 256, CancellationToken.None);
            throw new InvalidOperationException("Preview fixture accepted a corrupt image.");
        }
        catch (ObkException) { }
        var archive = store.LoadArchive(url, "anna", year)!;
        archive.Folders["received"].RemoveAll(message => message.Id == "preview-images");
        archive.Folders["received"].Add(new Message
        {
            Id = "preview-images", Title = "Fictional image attachments",
            Text = "<p>Images appear below this message. These are generated test pictures, not school data.</p>",
            SentDate = DateTimeOffset.Now.ToString("O"), Attachments = files.ToList()
        });
        store.SaveArchive(url, "anna", year, "Fictional school", archive.Folders);
        global::Android.Util.Log.Info("OBK.Verify", "Native JPEG/PNG preview bounds and corrupt-image rejection passed.");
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
