using System.Windows.Controls;
using OBK.Core;

namespace OBK.App;

public partial class AbsencesView : UserControl
{
    public AbsencesView() => InitializeComponent();
}

public sealed record AbsenceSection(ChildAbsences Child, IReadOnlyList<AbsenceRow> Rows);
