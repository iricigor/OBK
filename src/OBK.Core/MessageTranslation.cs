using OBK.Core.Localization;

namespace OBK.Core;

public sealed record TranslationRequest(string Text, Uri Destination, bool RequiresCopy);

/// <summary>Shared policy for explicit, consented translation in an external browser.</summary>
public static class MessageTranslation
{
    // Keep prefilled links below conservative browser/launcher URL limits, measured after UTF-8 escaping.
    public const int MaximumUrlLength = 1900;
    public static IReadOnlyList<string> TargetCodes { get; } = Array.AsReadOnly(["en", "uk", "de"]);

    public static bool IsAvailable(bool enabled, string interfaceLanguage) =>
        enabled && TargetCodes.Contains(interfaceLanguage);

    public static string PlainText(Message message)
    {
        var subject = string.Concat(MessageRenderer.Render(message.Title).Select(part => part.Text)).Trim();
        var body = string.Concat(MessageRenderer.Render(message.Text).Select(part => part.Text)).Trim();
        return string.Join("\n\n", new[] { subject, body }.Where(text => text.Length > 0));
    }

    public static TranslationRequest Prepare(string text, string targetLanguage)
    {
        if (!TargetCodes.Contains(targetLanguage)) throw new ObkException(SharedStrings.ErrorLanguageInvalid);
        var start = $"https://translate.google.com/?sl=auto&tl={targetLanguage}";
        var url = start + "&text=" + Uri.EscapeDataString(text) + "&op=translate";
        var copy = url.Length > MaximumUrlLength;
        return new(text, new Uri(copy ? start + "&op=translate" : url), copy);
    }

    /// <summary>Only a confirmed request can write to the clipboard or launch the external translator.</summary>
    public static async Task OpenAsync(Func<Task<TranslationRequest?>> confirm,
        Func<string, Task> copy, Func<Uri, Task> open)
    {
        if (await confirm() is not { } request) return;
        if (request.RequiresCopy) await copy(request.Text);
        await open(request.Destination);
    }
}
