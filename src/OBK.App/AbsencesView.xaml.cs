using System.Windows.Controls;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.App;

public partial class AbsencesView : UserControl
{
    public AbsencesView() => InitializeComponent();
}

public sealed class AbsenceTab(AbsenceView view, string title) : ObservableObject
{
    private IReadOnlyList<ChildAbsences> accounts = [];
    public AbsenceView View { get; } = view;
    public string Title { get; } = title;
    public string EmptyText => accounts.Count == 0 ? SharedStrings.AbsencesNoAccounts : "";
    public IEnumerable<AbsenceTabChild> Children => accounts.Select(child => new AbsenceTabChild(child, child.Rows(View)));

    internal void SetAccounts(IReadOnlyList<ChildAbsences> values)
    {
        accounts = values;
        Notify(nameof(Children));
        Notify(nameof(EmptyText));
    }
}

public sealed record AbsenceTabChild(ChildAbsences Child, IReadOnlyList<AbsenceRow> Rows);
