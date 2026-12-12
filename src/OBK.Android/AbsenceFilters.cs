using OBK.Core;

namespace OBK.AndroidApp;

internal static class AbsenceFilters
{
    internal static AbsenceTable Apply(AbsenceTable table, string query, bool hideZeroSubjects)
    {
        query = query.Trim();
        var rows = new List<AbsenceRow>();
        foreach (var row in table.Rows)
        {
            if (row.IsTotal)
            {
                rows.Add(row);
                continue;
            }
            if (hideZeroSubjects && row.Counters.TryGetValue("TotalAbsences", out var total) && total == 0)
                continue;
            if (query.Length == 0 || row.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase))
                rows.Add(row);
            else if (row.IsGroup)
            {
                var days = row.Days!.Where(day => day.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToArray();
                if (days.Length > 0)
                    rows.Add(row with
                    {
                        Days = days,
                        Counters = table.Columns.ToDictionary(key => key, key => days.Sum(day => day.Counters[key]))
                    });
            }
        }
        return table with { Rows = rows };
    }
}
