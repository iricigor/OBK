using OBK.Core;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace OBK.Verification;

internal sealed class InitialDownloadFixture(bool automatic = false, bool failMarks = false, bool failMessages = false,
    byte[]? previewImage = null) : HttpMessageHandler
{
    internal const string Url = "https://login-verification.example";
    internal int SignIns { get; private set; }
    internal int MarksRequests { get; private set; }
    internal int AbsenceRequests { get; private set; }
    private readonly TaskCompletionSource messages = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource one = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource three = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource allowMessages = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource allowOne = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource allowThree = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal Task MessagesRequested => messages.Task;
    internal Task OneAttachmentReady => one.Task;
    internal Task ThreeAttachmentsReady => three.Task;
    internal void ContinueMessages() => allowMessages.TrySetResult();
    internal void ContinueAfterOne() => allowOne.TrySetResult();
    internal void ContinueAfterThree() => allowThree.TrySetResult();
    internal void ContinueAll() { ContinueMessages(); ContinueAfterOne(); ContinueAfterThree(); }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path == "/api/login")
        {
            SignIns++;
            return Json(new { access_token = "fictional-verification-token" });
        }
        if (path == "/api/3/user") return Json(new
        {
            SchoolOrganizationName = "Example School",
            EnabledModules = new[]
            {
                new { Module = "Marks", Rights = new[] { "ShowMarks" } },
                new { Module = "Absence", Rights = new[] { "ShowAbsencePercentage" } }
            }
        });
        if (path == "/api/3/absence/student" && request.Method == HttpMethod.Get)
        {
            AbsenceRequests++;
            return Json(new
            {
                Absences = new[]
                {
                    new { Date = "2026-11-27T00:00:00+01:00", Unsolved = 0, Ok = 2, Missed = 0, Late = 1,
                        Soon = 0, School = 0, DistanceTeaching = 0 }
                },
                AbsencesPerSubject = new[]
                {
                    new { SubjectName = "Mathematics", LessonsCount = 18, Base = 2, Late = 1, Soon = 0,
                        School = 0, DistanceTeaching = 0 }
                }
            });
        }
        if (path == "/api/3/marks")
        {
            MarksRequests++;
            return failMarks ? new(HttpStatusCode.Forbidden) : Json(new MarksData
            {
                Subjects =
                [
                    new()
                    {
                        Subject = new() { Id = "math", Name = "Mathematics" },
                        Marks =
                        [
                            new()
                            {
                                Id = "first-mark", SubjectId = "math", MarkText = "2", Weight = 1,
                                MarkDate = SchoolYear.Current().Start.AddDays(1).ToString("O"),
                                EditDate = SchoolYear.Current().Start.AddDays(1).ToString("O")
                            }
                        ]
                    }
                ]
            });
        }
        if (path.StartsWith("/api/3/komens/messages/", StringComparison.Ordinal))
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var first = body.RootElement.GetProperty("Pagination").GetProperty("PageNumber").GetInt32() == 1;
            if (path.EndsWith("/received", StringComparison.Ordinal) && first)
            {
                messages.TrySetResult();
                await PauseAsync(allowMessages, TimeSpan.FromSeconds(10), cancellationToken);
                if (failMessages) return new(HttpStatusCode.Forbidden);
                var year = SchoolYear.Current();
                Message Make(string id, string title, int day, List<Attachment>? files = null) => new()
                {
                    Id = id, Title = title, Text = "<p>Fictional message for login/download verification. No school is contacted.</p>",
                    SentDate = year.Start.AddDays(day).ToString("O"),
                    Sender = JsonSerializer.SerializeToElement(new { Name = "Eva Svobodova" }), Attachments = files ?? []
                };
                return Json(new
                {
                    Messages = new[]
                    {
                        Make("trip", "School trip to Brno", 4, Enumerable.Range(1, 17).Select(index => new Attachment
                        {
                            Id = $"file-{index}",
                            Name = previewImage is not null && index <= 2 ? $"image-{index}.png" :
                                index == 1 ? "welcome.txt" : index == 2 ? "trip-details.txt" : $"trip-note-{index:00}.txt"
                        }).ToList()),
                        Make("lunch", "Change to the lunch menu", 3),
                        Make("evaluation", "Mathematics evaluation", 2),
                        Make("meeting", "Parent meeting next Thursday", 1)
                    }
                });
            }
            return Json(new { Messages = Array.Empty<Message>() });
        }
        if (path.StartsWith("/api/3/komens/attachment/file-", StringComparison.Ordinal))
        {
            var index = int.Parse(path[(path.LastIndexOf('-') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
            if (index == 2)
            {
                one.TrySetResult();
                await PauseAsync(allowOne, TimeSpan.FromSeconds(60), cancellationToken);
            }
            if (index == 4)
            {
                three.TrySetResult();
                await PauseAsync(allowThree, TimeSpan.FromSeconds(60), cancellationToken);
            }
            if (previewImage is not null && index <= 2)
                return new(HttpStatusCode.OK) { Content = new ByteArrayContent(previewImage) };
            return new(HttpStatusCode.OK) { Content = new StringContent("Fictional attachment content.", Encoding.UTF8, "text/plain") };
        }
        throw new ObkException("Unexpected request in the isolated login verification fixture.");
    }

    private async Task PauseAsync(TaskCompletionSource gate, TimeSpan duration, CancellationToken cancellation)
    {
        if (!automatic) { await gate.Task.WaitAsync(cancellation); return; }
        using var delayCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        await Task.WhenAny(gate.Task, Task.Delay(duration, delayCancellation.Token)).WaitAsync(cancellation);
        await delayCancellation.CancelAsync();
    }

    private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json")
    };
}
