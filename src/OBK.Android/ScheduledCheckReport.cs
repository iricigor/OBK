using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal enum CheckOutcome { Checked, SignInNeeded, Failed }

/// <summary>One child's result in a scheduled check; <paramref name="Arrivals"/> are the messages that check downloaded.</summary>
internal sealed record ChildCheck(Login Account, string Child, CheckOutcome Outcome, IReadOnlyList<CheckArrival> Arrivals);

internal sealed record CheckArrival(Message Message, string Folder);

/// <summary>Localized notification templates, passed in so the composition does not depend on Android resources.</summary>
internal sealed record CheckTexts(
    string NewOne, string NewFew, string NewMany, string Arrival, string ArrivalFrom, string ArrivalFromWithoutChild,
    string MoreOne, string MoreFew, string MoreMany,
    string NotCheckedSignIn, string NotCheckedFailed, string NoNewTitle, string NotCheckedTitle, string Checked, string ListAnd);

/// <summary>A notification line; <paramref name="Child"/> is the child label it starts with, shown in bold.</summary>
internal sealed record CheckLine(string Text, string? Child = null);

/// <summary>
/// An arrival summary, or (<paramref name="IsStatus"/>) an empty-run status that replaces the previous one.
/// <paramref name="PublicTitle"/> names no child, sender, or subject; <paramref name="When"/> is the newest arrival's time.
/// </summary>
internal sealed record CheckNotification(bool IsStatus, string Title, IReadOnlyList<CheckLine> Lines,
    NotificationDestination Destination, string PublicTitle, DateTimeOffset? When = null);

internal static class ScheduledCheckReport
{
    /// <summary>The most arrival lines one notification lists; when more arrived, the last of them reads "+N more".</summary>
    internal const int MaxArrivalLines = 5;

    /// <summary>
    /// Inbox and Noticeboard messages a check downloaded that are not opened in the reader. Without an archive for
    /// the current school year, every unopened message counts; an account's very first download was just recorded
    /// as opened, as the reader's first load would, so it announces nothing.
    /// </summary>
    internal static IReadOnlyList<CheckArrival> Arrivals(Dictionary<string, List<Message>>? before,
        Dictionary<string, List<Message>> after, IReadOnlySet<string> opened)
    {
        HashSet<string> known = before is null ? [] : Ids(before);
        return new[] { "received", "noticeboard" }
            .SelectMany(folder => after[folder].Select(message => new CheckArrival(message, folder)))
            .Where(arrival => !known.Contains(arrival.Message.Id) && !opened.Contains(arrival.Message.Id))
            .DistinctBy(arrival => arrival.Message.Id).ToArray();
    }

    /// <summary>True when a sync added or removed messages, so a running reader should reload its archives.</summary>
    internal static bool Changed(Dictionary<string, List<Message>>? before, Dictionary<string, List<Message>> after) =>
        before is null || !Ids(before).SetEquals(Ids(after));

    /// <summary>
    /// One summary of every child's arrivals, newest first, followed by the children that could not be checked.
    /// A single arrival is titled with its sender, above its subject; only mixed-account summaries name children.
    /// Without arrivals, a status only
    /// when <paramref name="reportEmpty"/> is set; null when nothing should be posted.
    /// </summary>
    internal static CheckNotification? Compose(IReadOnlyList<ChildCheck> checks, bool reportEmpty, string time, CheckTexts texts)
    {
        var notChecked = checks.Where(check => check.Outcome != CheckOutcome.Checked)
            .Select(check => new CheckLine(Localized.Format(check.Outcome == CheckOutcome.SignInNeeded
                ? texts.NotCheckedSignIn : texts.NotCheckedFailed, check.Child)))
            .ToList();
        var arrivals = checks.SelectMany(check => check.Arrivals.Select(arrival =>
                (check.Child, arrival.Message, arrival.Folder)))
            .OrderByDescending(arrival => arrival.Message.Date).ToList();
        if (arrivals.Count > 0)
        {
            var destination = new NotificationDestination(
                checks.Where(check => check.Arrivals.Count > 0).Select(check => NotificationDestination.AccountId(check.Account))
                    .Distinct(StringComparer.Ordinal).ToArray(),
                arrivals.Any(arrival => arrival.Folder == "received") ? "received" : "noticeboard");
            var showChild = destination.AccountIds.Count > 1;
            var count = Localized.Plural(arrivals.Count, texts.NewOne, texts.NewFew, texts.NewMany);
            var title = count;
            List<CheckLine> lines;
            if (arrivals.Count == 1)
            {
                var (_, message, _) = arrivals[0];
                var sender = OneLine(message.SenderName);
                title = sender.Length > 0 ? sender : count;
                lines = [new CheckLine(OneLine(message.Title))];
            }
            else
            {
                var shown = arrivals.Count <= MaxArrivalLines ? arrivals.Count : MaxArrivalLines - 1;
                lines = arrivals.Take(shown).Select(arrival =>
                {
                    var sender = OneLine(arrival.Message.SenderName);
                    var subject = OneLine(arrival.Message.Title);
                    var text = showChild
                        ? sender.Length > 0
                            ? Localized.Format(texts.ArrivalFrom, arrival.Child, sender, subject)
                            : Localized.Format(texts.Arrival, arrival.Child, subject)
                        : sender.Length > 0
                            ? Localized.Format(texts.ArrivalFromWithoutChild, sender, subject)
                            : subject;
                    return new CheckLine(text, showChild ? arrival.Child : null);
                }).ToList();
                if (shown < arrivals.Count)
                    lines.Add(new CheckLine(Localized.Plural(arrivals.Count - shown, texts.MoreOne, texts.MoreFew, texts.MoreMany)));
            }
            return new(false, title, [.. lines, .. notChecked], destination, count, arrivals[0].Message.Date);
        }
        if (!reportEmpty || checks.Count == 0) return null;
        var checkedChildren = checks.Where(check => check.Outcome == CheckOutcome.Checked).Select(check => check.Child).ToList();
        if (checkedChildren.Count == 0)
            return new(true, texts.NotCheckedTitle, notChecked, NotificationDestination.AllInbox, texts.NotCheckedTitle);
        return new(true, texts.NoNewTitle,
            [new CheckLine(Localized.Format(texts.Checked, Names(checkedChildren, texts.ListAnd), time)), .. notChecked],
            NotificationDestination.AllInbox, texts.NoNewTitle);
    }

    private static string Names(IReadOnlyList<string> names, string and) => names.Count == 1 ? names[0] :
        Localized.Format(and, string.Join(", ", names.Take(names.Count - 1)), names[^1]);

    private static string OneLine(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static HashSet<string> Ids(Dictionary<string, List<Message>> folders) =>
        folders.Values.SelectMany(folder => folder).Select(message => message.Id).ToHashSet(StringComparer.Ordinal);
}
