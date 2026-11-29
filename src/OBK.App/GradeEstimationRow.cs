using OBK.Core;
using OBK.Core.Localization;
using System.Windows.Input;

namespace OBK.App;

public sealed class GradeEstimationRow : ObservableObject
{
    private readonly Func<GradeEstimation, Task> save;
    private GradeEstimation value = new();
    private bool masterEnabled = true;
    private string error = "";

    public GradeEstimationRow(Login? owner, Func<GradeEstimation, Task> save, Action<string> reportError)
    {
        Owner = owner;
        this.save = save;
        void Report(string message) { Error = message; reportError(message); }
        ToggleCommand = new AsyncCommand(_ => SaveAsync(value with { Enabled = !value.Enabled }), Report,
            _ => ShowSwitch && MasterEnabled);
        DecreaseCommand = new AsyncCommand(_ => SaveAsync(value with { Offset = value.Offset - 0.01m }), Report,
            _ => CanEdit && value.Offset > 0.01m);
        IncreaseCommand = new AsyncCommand(_ => SaveAsync(value with { Offset = value.Offset + 0.01m }), Report,
            _ => CanEdit && value.Offset < 0.99m);
    }

    public Login? Owner { get; }
    public string Name => Owner is { } owner ? AccountRow.LabelFor(owner) : SharedStrings.GradeEstimationOffset;
    public string OffsetLabel => ShowSwitch ? Name + ": " + SharedStrings.GradeEstimationOffset : Name;
    public string DecreaseLabel => Name + ": " + SharedStrings.GradeEstimationDecrease;
    public string IncreaseLabel => Name + ": " + SharedStrings.GradeEstimationIncrease;
    public string Detail => Owner is { } owner ? string.Join("\n", new[] { Name, owner.SchoolName }
        .Where(text => !string.IsNullOrWhiteSpace(text)).Distinct()) : Help;
    public bool ShowSwitch => Owner is not null;
    public bool MasterEnabled => masterEnabled;
    public bool Enabled => value.Enabled;
    public bool CanEdit => masterEnabled && (!ShowSwitch || value.Enabled);
    public string OffsetText => GradeScale.Format(value.Offset);
    public string Help => SharedStrings.GradeEstimationRange + "\n" +
        Localized.Format(SharedStrings.GradeEstimationPreview, GradeScale.Format(1 + value.Offset));
    public string Error
    {
        get => error;
        private set { if (Set(ref error, value)) Notify(nameof(HasError)); }
    }
    public bool HasError => Error.Length > 0;
    public ICommand ToggleCommand { get; }
    public ICommand DecreaseCommand { get; }
    public ICommand IncreaseCommand { get; }

    public void Update(GradeEstimation selected, bool master)
    {
        value = selected;
        masterEnabled = master;
        Error = "";
        foreach (var property in new[] { nameof(MasterEnabled), nameof(Enabled), nameof(CanEdit), nameof(OffsetText),
            nameof(Help), nameof(HasError) }) Notify(property);
        CommandManager.InvalidateRequerySuggested();
    }

    public async Task CommitOffsetAsync(string text)
    {
        try { await SaveAsync(value with { Offset = GradeEstimation.ParseOffset(text) }); }
        catch (ObkException failure)
        {
            Error = failure.Message;
            throw;
        }
    }

    private async Task SaveAsync(GradeEstimation selected)
    {
        selected.Validate();
        await save(selected);
    }
}
