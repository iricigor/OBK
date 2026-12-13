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
    public MarksView()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible && DataContext is MarksViewModel vm) vm.CloseSimulationCommand.Execute(null);
        };
        SimulationPage.IsVisibleChanged += (_, _) =>
        {
            if (SimulationPage.IsVisible) ((Button)SimulationPage.FindName("SimulationBack")).Focus();
            else if (OpenSimulation.IsVisible) OpenSimulation.Focus();
        };
    }

    private void OverviewSizeChanged(object sender, SizeChangedEventArgs e) =>
        OverviewHeaderScroll.MaxHeight = Math.Max(0, e.NewSize.Height - 120);

    private void OpenHistoryInfo(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { ToolTip: ToolTip tooltip } target)
        {
            tooltip.PlacementTarget = target;
            tooltip.IsOpen = true;
        }
    }

    private void CloseHistoryInfo(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { ToolTip: ToolTip tooltip }) tooltip.IsOpen = false;
    }

    private void HistoryInfoKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Escape) return;
        CloseHistoryInfo(sender, e);
        e.Handled = true;
    }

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
