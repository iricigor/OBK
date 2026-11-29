using System.Windows;
using System.Windows.Controls;

namespace OBK.App;

public partial class MarksView : UserControl
{
    public static readonly DependencyProperty ListWidthProperty = DependencyProperty.Register(
        nameof(ListWidth), typeof(GridLength), typeof(MarksView), new PropertyMetadata(new GridLength(360)));
    public GridLength ListWidth
    {
        get => (GridLength)GetValue(ListWidthProperty);
        set => SetValue(ListWidthProperty, value);
    }
    public MarksView() => InitializeComponent();

    private void AssessmentEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (DataContext is MarksViewModel vm && sender is FrameworkElement { DataContext: OBK.Core.MarksEntry { Assessment: { } mark } })
            vm.HoveredMarkId = mark.Id;
    }

    private void AssessmentLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (DataContext is MarksViewModel vm && sender is FrameworkElement { DataContext: OBK.Core.MarksEntry { Assessment: { } mark } } &&
            vm.HoveredMarkId == mark.Id)
            vm.HoveredMarkId = null;
    }
}
