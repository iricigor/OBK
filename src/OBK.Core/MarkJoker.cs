using System.ComponentModel;
using OBK.Core.Localization;

namespace OBK.Core;

// "Simulate joker" (žolík): erase one recorded mark and compare the averages without it.
public sealed class MarkJoker : INotifyPropertyChanged
{
    private readonly MarkSimulation source;
    private string? erasedId;

    private MarkJoker(MarkSimulation source) => this.source = source;

    // Same eligibility as adding a mark, so both modes agree on which marks count.
    public static MarkJoker? For(MarksEntry entry) => MarkSimulation.For(entry) is { } source ? new(source) : null;

    public GradeAverage Current => source.Current;
    public string CurrentSemester => source.CurrentSemester;
    public bool HasEstimates => source.HasEstimates;
    public string EstimationNotice => source.EstimationNotice;
    public bool HasSkipped => source.HasSkipped;
    public string SkippedNotice => source.SkippedNotice;
    public string? ErasedId => erasedId;
    private GradeItem? Erased => erasedId is null ? null : source.Items.FirstOrDefault(item => item.Mark.Id == erasedId);

    // Only marks that contribute to the average can be erased; zero weights and skipped text marks cannot.
    public bool CanErase(string? id) => source.Items.Any(item => item.Mark.Id == id && item.Grade is not null && item.Mark.Weight > 0);

    // Erases the mark, moves the joker to it, or restores it when it is already erased.
    public void Toggle(string? id)
    {
        if (id is not null && id == erasedId) erasedId = null;
        else if (CanErase(id)) erasedId = id;
        else return;
        Changed();
    }

    public GradeAverage? Result => Erased is { } item && source.TotalWeight - item.Mark.Weight!.Value is var rest && rest > 0
        ? MarkSimulation.Average((source.WeightedTotal - item.Grade!.Value * item.Mark.Weight.Value) / rest) : null;
    public bool NeedsSelection => erasedId is null;
    public bool NoneRemaining => erasedId is not null && Result is null;
    public bool HasErased => erasedId is not null;
    public string ErasedText => Erased is { } item
        ? Localized.Format(SharedStrings.JokerErased, item.Mark.DisplayText.Trim(),
            item.Mark.Weight!.Value.ToString(LanguageSettings.Culture),
            item.Mark.Date.ToString(SharedStrings.DateShortFormat, LanguageSettings.Culture))
        : "";
    public string ResultAverageText => Result?.Text ?? "—";
    public string ResultSemesterText => Result?.Band.ToString(LanguageSettings.Culture) ?? "—";
    public int? ResultBand => Result?.Band;

    // The real assessments only; the erased one is drawn hatched gray.
    public SubjectGrades Timeline => new(Current, source.Items
        .Select(item => item.Mark.Id == erasedId ? item with { Excluded = true } : item).ToArray());

    public void Reset()
    {
        if (erasedId is null) return;
        erasedId = null;
        Changed();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
}
