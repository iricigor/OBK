using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using OBK.Core;

namespace OBK.App;

public partial class MarkSimulationView : UserControl
{
    public MarkSimulationView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => ClearGradeSelection();
    }

    private void GradeSelected(object sender, RoutedEventArgs e)
    {
        if (DataContext is MarkSimulation simulation && sender is RadioButton { Tag: string value })
            simulation.Grade = int.Parse(value, CultureInfo.InvariantCulture);
    }

    private void DecreaseWeight(object sender, RoutedEventArgs e) => (DataContext as MarkSimulation)?.StepWeight(-1);

    private void IncreaseWeight(object sender, RoutedEventArgs e) => (DataContext as MarkSimulation)?.StepWeight(1);

    private void ResetSimulation(object sender, RoutedEventArgs e)
    {
        if (DataContext is MarkSimulation simulation) simulation.Reset();
        ClearGradeSelection();
    }

    private void ClearGradeSelection()
    {
        if (SimulationGrade1.Parent is Panel panel)
            foreach (var button in panel.Children.OfType<RadioButton>()) button.IsChecked = false;
    }
}
