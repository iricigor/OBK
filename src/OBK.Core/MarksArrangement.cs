namespace OBK.Core;

public enum MarksSort { Date, Subject, Title }

public enum MarksGrouping { None, Date, Child, Subject }

public static class MarksArrangement
{
    public static IReadOnlyList<MarksEntry> Arrange(IEnumerable<MarksEntry> entries, MarksSort sort,
        MarksGrouping grouping, DateTime today)
    {
        var rows = entries.ToArray();
        if (!Enum.IsDefined(sort) || !Enum.IsDefined(grouping))
            throw new ObkException(Localization.SharedStrings.MarksArrangementInvalid);
        if (rows.Any(entry => entry.Assessment is null))
            throw new ArgumentException("Only individual assessments can be arranged.", nameof(entries));
        var comparer = StringComparer.Create(Localization.LanguageSettings.Culture, true);
        IOrderedEnumerable<MarksEntry> Within(IEnumerable<MarksEntry> source)
        {
            var ordered = sort switch
            {
                MarksSort.Subject => source.OrderBy(entry => entry.Subject.Subject.Name, comparer),
                MarksSort.Title => source.OrderBy(entry => entry.Title, comparer),
                _ => source.OrderByDescending(entry => entry.Assessment!.Date)
            };
            return ordered.ThenByDescending(entry => entry.Assessment!.Date)
                .ThenByDescending(entry => entry.Assessment!.Edited)
                .ThenBy(entry => entry.Key, StringComparer.Ordinal)
                .ThenBy(entry => entry.Assessment!.Id, StringComparer.Ordinal);
        }
        if (grouping == MarksGrouping.None)
            return Within(rows).Select((entry, index) => entry with
            {
                GroupKey = "", GroupLabel = "", IsAlternate = index % 2 == 1
            }).ToArray();
        string Label(MarksEntry entry) => grouping switch
        {
            MarksGrouping.Date => MessageInsights.DateGroup(entry.Assessment!.Date, today),
            MarksGrouping.Child => entry.OwnerLabel,
            _ => entry.Subject.Subject.Name
        };
        string Key(MarksEntry entry) => grouping == MarksGrouping.Child
            ? entry.Owner.Url + "\n" + entry.Owner.Username : MessageInsights.Fold(Label(entry));
        var groups = rows.OrderByDescending(entry => entry.Assessment!.Date).GroupBy(Key)
            .Select(group => (Key: group.Key, Label: Label(group.First()), Rows: group));
        if (grouping != MarksGrouping.Date)
            groups = groups.OrderBy(group => group.Label, comparer).ThenBy(group => group.Key, StringComparer.Ordinal);
        return groups.SelectMany(group => Within(group.Rows).Select((entry, index) => entry with
        {
            GroupKey = group.Key, GroupLabel = group.Label, IsAlternate = index % 2 == 1
        })).ToArray();
    }
}
