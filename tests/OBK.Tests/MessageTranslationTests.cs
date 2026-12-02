using OBK.Core;
using Xunit;

namespace OBK.Tests;

public sealed class MessageTranslationTests
{
    [Fact]
    public void PayloadContainsOnlyRenderedSubjectAndBody()
    {
        var message = new Message
        {
            Id = "private-id", SentDate = "2026-11-29T12:00:00Z", Title = "<b>Výlet &amp; oběd</b>",
            Text = "<p>Dobrý den.</p><p>Voda &amp; oběd.<br>V 8:15.</p><script>secret()</script><style>hidden</style>",
            Attachments = [new Attachment { Id = "private-file", Name = "not-translated.pdf" }]
        };
        Assert.Equal("Výlet & oběd\n\nDobrý den.\nVoda & oběd.\nV 8:15.", MessageTranslation.PlainText(message));
    }

    [Fact]
    public void PrefilledUrlRoundTripsUnicodeAndQueryCharacters()
    {
        const string text = "Příští výlet\nЇжа & вода? #1 + 50% / 😀";
        var request = MessageTranslation.Prepare(text, "uk");
        Assert.False(request.RequiresCopy);
        Assert.Equal("translate.google.com", request.Destination.Host);
        Assert.StartsWith("https://translate.google.com/?sl=auto&tl=uk&text=", request.Destination.AbsoluteUri);
        var encoded = request.Destination.Query.Split("&text=")[1].Split("&op=")[0];
        Assert.Equal(text, Uri.UnescapeDataString(encoded));
        Assert.True(request.Destination.AbsoluteUri.Length <= MessageTranslation.MaximumUrlLength);
    }

    [Fact]
    public void FallbackUsesEncodedUrlLengthAndNeverTruncatesClipboardText()
    {
        var overhead = MessageTranslation.Prepare("", "de").Destination.AbsoluteUri.Length;
        var fitting = MessageTranslation.Prepare(new string('a', MessageTranslation.MaximumUrlLength - overhead), "de");
        Assert.False(fitting.RequiresCopy);
        Assert.Equal(MessageTranslation.MaximumUrlLength, fitting.Destination.AbsoluteUri.Length);
        var overflowing = MessageTranslation.Prepare(fitting.Text + "a", "de");
        Assert.True(overflowing.RequiresCopy);
        Assert.Equal(fitting.Text + "a", overflowing.Text);
        Assert.DoesNotContain("text=", overflowing.Destination.Query);
        var unicode = new string('ě', 400);
        Assert.True(MessageTranslation.Prepare(unicode, "de").RequiresCopy);
        Assert.Equal(unicode, MessageTranslation.Prepare(unicode, "de").Text);
    }

    [Theory]
    [InlineData(true, "en", true)]
    [InlineData(true, "uk", true)]
    [InlineData(true, "de", true)]
    [InlineData(true, "cs", false)]
    [InlineData(false, "de", false)]
    public void AvailabilityRequiresEnabledNonCzechInterface(bool enabled, string language, bool expected) =>
        Assert.Equal(expected, MessageTranslation.IsAvailable(enabled, language));

    [Theory]
    [InlineData("cs")]
    [InlineData("en&text=secret")]
    public void UnsupportedTargetsCannotAlterTheDestination(string target) =>
        Assert.Throws<ObkException>(() => MessageTranslation.Prepare("test", target));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationNeverCopiesOrLaunches(bool longText)
    {
        var request = MessageTranslation.Prepare(new string('a', longText ? 3000 : 10), "en");
        await MessageTranslation.OpenAsync(() => Task.FromResult<TranslationRequest?>(null),
            _ => throw new InvalidOperationException("Copied without consent."),
            _ => throw new InvalidOperationException("Launched without consent."));
        Assert.Equal(longText, request.RequiresCopy);
    }

    [Fact]
    public async Task ConfirmedFallbackCopiesBeforeOpeningAndCopyFailurePreventsLaunch()
    {
        var request = MessageTranslation.Prepare(new string('a', 3000), "en");
        var calls = new List<string>();
        await MessageTranslation.OpenAsync(() => Task.FromResult<TranslationRequest?>(request),
            text => { Assert.Equal(request.Text, text); calls.Add("copy"); return Task.CompletedTask; },
            uri => { Assert.Equal(request.Destination, uri); calls.Add("open"); return Task.CompletedTask; });
        Assert.Equal(["copy", "open"], calls);
        await Assert.ThrowsAsync<IOException>(() => MessageTranslation.OpenAsync(
            () => Task.FromResult<TranslationRequest?>(request),
            _ => throw new IOException("Clipboard unavailable."),
            _ => throw new InvalidOperationException("Launched after failed copy.")));
    }

    [Fact]
    public async Task ShortRequestOnlyLaunchesAfterConsentAndReportsLaunchFailure()
    {
        var request = MessageTranslation.Prepare("Dobrý den", "en");
        var confirmed = false;
        await Assert.ThrowsAsync<IOException>(() => MessageTranslation.OpenAsync(
            () => { confirmed = true; return Task.FromResult<TranslationRequest?>(request); },
            _ => throw new InvalidOperationException("Unnecessary clipboard write."),
            _ => { Assert.True(confirmed); throw new IOException("Browser unavailable."); }));
    }
}
