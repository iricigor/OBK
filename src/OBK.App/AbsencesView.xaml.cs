using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.App;

public partial class AbsencesView : UserControl
{
    public AbsencesView() => InitializeComponent();

    private void ShowInfo(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ToolTip: ToolTip tip } button)
        {
            tip.PlacementTarget = button;
            tip.IsOpen = true;
        }
    }

    private void LoadTable(object sender, RoutedEventArgs e)
    {
        if (sender is DataGrid { Columns.Count: 0 } grid)
            ConfigureTable(grid, grid.DataContext as AbsenceTable);
    }

    private void ChangeTable(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is DataGrid grid)
            ConfigureTable(grid, e.NewValue as AbsenceTable);
    }

    private static void ConfigureTable(DataGrid grid, AbsenceTable? table)
    {
        grid.Columns.Clear();
        if (table is null) return;
        AddColumn(table.RowHeading, new Binding(nameof(AbsenceRow.Title)), isLabel: true);
        var palette = 0;
        for (var index = 0; index < table.Columns.Count; index++)
        {
            var key = table.Columns[index];
            AddColumn(AbsenceTable.ColumnLabel(key), new Binding($"Counters[{key}]")
            {
                StringFormat = "N0", ConverterCulture = LanguageSettings.Culture, TargetNullValue = "\u2014"
            }, color: AbsenceTable.IsSummaryColumn(key) ? null : palette++ % 6);
        }

        void AddColumn(string title, Binding binding, bool isLabel = false, int? color = null)
        {
            var header = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold };
            header.SetResourceReference(TextBlock.ForegroundProperty, color is int n ? $"Avatar{n}Fg" : "TextPrimary");
            var headerStyle = new Style(typeof(DataGridColumnHeader));
            headerStyle.Setters.Add(new Setter(BackgroundProperty,
                new DynamicResourceExtension(color is int i ? $"Avatar{i}Bg" : "HeaderSurface")));
            headerStyle.Setters.Add(new Setter(PaddingProperty, new Thickness(10, 7, 10, 7)));
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = header, Binding = binding, MinWidth = isLabel ? 120 : 66,
                HeaderStyle = headerStyle,
                ElementStyle = (Style)grid.FindResource(isLabel ? "AbsenceRowLabel" : "AbsenceCounterCell"),
                Width = DataGridLength.Auto
            });
        }
    }
}

public sealed record AbsenceSection(ChildAbsences Child, AbsenceTable Table, bool ShowName);
