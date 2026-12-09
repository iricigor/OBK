using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.App;

public partial class AbsencesView : UserControl
{
    private static readonly ConditionalWeakTable<DataGrid, HashSet<string>> ExpandedMonths = new();
    private static readonly ConditionalWeakTable<AbsenceTable, SortState> Sorts = new();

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
        {
            ExpandedMonths.Remove(grid);
            ConfigureTable(grid, e.NewValue as AbsenceTable);
        }
    }

    private void ToggleMonth(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AbsenceGridItem item } element &&
            FindParent<DataGrid>(element) is { } grid)
            Toggle(grid, item);
        e.Handled = true;
    }

    private void ClickRow(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGrid grid && e.OriginalSource is DependencyObject source &&
            FindParent<DataGridRow>(source) is { Item: AbsenceGridItem item })
            Toggle(grid, item);
    }

    private void PressRow(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space && sender is DataGrid { CurrentItem: AbsenceGridItem { Row.IsGroup: true } item } grid)
        {
            Toggle(grid, item);
            e.Handled = true;
        }
    }

    private void SortTable(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        if (sender is not DataGrid { DataContext: AbsenceTable table } || e.Column.SortMemberPath is not { Length: > 0 } key) return;
        var state = Sorts.GetOrCreateValue(table);
        if (state.Key != key) (state.Key, state.Descending) = (key, true);
        else if (state.Descending) state.Descending = false;
        else state.Key = null;
        foreach (var grid in Descendants<DataGrid>(this).Where(grid => ReferenceEquals(grid.DataContext, table)).ToArray())
        {
            ConfigureTable(grid, table);
            if (grid == sender) grid.Focus();
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    private static AbsenceTable Sorted(AbsenceTable table) =>
        Sorts.TryGetValue(table, out var state) ? table.Sorted(state.Key, state.Descending) : table;

    private static void Toggle(DataGrid grid, AbsenceGridItem item)
    {
        if (!item.Row.IsGroup || grid.DataContext is not AbsenceTable table) return;
        var expanded = ExpandedMonths.GetOrCreateValue(grid);
        if (!expanded.Remove(item.Row.Title)) expanded.Add(item.Row.Title);
        grid.ItemsSource = Items(Sorted(table), expanded);
        grid.SelectedItem = grid.CurrentItem = ((IEnumerable<AbsenceGridItem>)grid.ItemsSource).First(row => row.Row == item.Row);
        grid.Focus();
    }

    private static IReadOnlyList<AbsenceGridItem> Items(AbsenceTable table, HashSet<string> expanded)
    {
        var items = new List<AbsenceGridItem>();
        foreach (var row in table.Rows)
        {
            var open = row.IsGroup && expanded.Contains(row.Title);
            items.Add(new(row, IsDay: false, open));
            if (open) items.AddRange(row.Days!.Select(day => new AbsenceGridItem(day, IsDay: true, IsExpanded: false)));
        }
        return items;
    }

    private static T? FindParent<T>(DependencyObject? element) where T : DependencyObject
    {
        while (element is not null and not T)
            element = element is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        return element as T;
    }

    private static void ConfigureTable(DataGrid grid, AbsenceTable? table)
    {
        grid.Columns.Clear();
        grid.ItemsSource = null;
        if (table is null) return;
        var summary = grid.Name == "SummaryGrid";
        if (summary && !table.HasSummary) return;
        Sorts.TryGetValue(table, out var sort);
        grid.ItemsSource = Items(Sorted(table), ExpandedMonths.GetOrCreateValue(grid));
        if (summary || !table.HasSummary)
            grid.Columns.Add(new DataGridTemplateColumn
            {
                Header = Header(table.RowHeading, null, TextAlignment.Left),
                HeaderStyle = HeaderStyle(HorizontalAlignment.Left),
                CellTemplate = (DataTemplate)grid.FindResource("AbsenceTitleCell"),
                MinWidth = summary ? 150 : 190, Width = DataGridLength.Auto, CanUserSort = false
            });
        var palette = 0;
        foreach (var key in summary ? table.SummaryColumns : table.DetailColumns)
        {
            var sortable = table.IsSortable(key);
            var label = AbsenceTable.ColumnLabel(key) + (sort?.Key != key ? "" : sort.Descending ? " \u25BE" : " \u25B4");
            if (key == "AbsenceRate")
            {
                grid.Columns.Add(new DataGridTemplateColumn
                {
                    Header = Header(label, null, TextAlignment.Center), HeaderStyle = HeaderStyle(HorizontalAlignment.Stretch, sortable),
                    SortMemberPath = key, CanUserSort = sortable, CellTemplate = (DataTemplate)grid.FindResource("AbsenceRateCell"), MinWidth = 104
                });
                continue;
            }
            var cell = new Style(typeof(TextBlock), (Style)grid.FindResource("AbsenceCounterCell"));
            if (key == "TotalAbsences") cell.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.SemiBold));
            var zero = new DataTrigger { Binding = new Binding($"Row.Counters[{key}]"), Value = 0L };
            zero.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("AbsenceMuted")));
            cell.Triggers.Add(zero);
            int? color = summary ? null : palette++ % 6;
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = Header(label, color, TextAlignment.Center), HeaderStyle = HeaderStyle(HorizontalAlignment.Stretch, sortable),
                SortMemberPath = key, CanUserSort = sortable, Binding = new Binding($"Cells[{key}]"), ElementStyle = cell,
                MinWidth = summary ? 84 : 104, Width = summary ? DataGridLength.Auto : new DataGridLength(1, DataGridLengthUnitType.Star)
            });
        }

        static FrameworkElement Header(string title, int? color, TextAlignment alignment)
        {
            var text = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextAlignment = alignment };
            text.SetResourceReference(TextBlock.ForegroundProperty, color is int n ? $"Avatar{n}Fg" : "TextPrimary");
            if (color is not int i) return text;
            var pill = new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(10, 5, 10, 5), Child = text };
            pill.SetResourceReference(Border.BackgroundProperty, $"Avatar{i}Bg");
            return pill;
        }

        static Style HeaderStyle(HorizontalAlignment alignment, bool sortable = false)
        {
            var style = new Style(typeof(DataGridColumnHeader));
            if (sortable)
            {
                style.Setters.Add(new Setter(CursorProperty, Cursors.Hand));
                style.Setters.Add(new Setter(ToolTipProperty, SharedStrings.AbsencesSortHint));
            }
            style.Setters.Add(new Setter(BackgroundProperty, new DynamicResourceExtension("HeaderSurface")));
            style.Setters.Add(new Setter(PaddingProperty, new Thickness(alignment == HorizontalAlignment.Left ? 10 : 4, 6, 4, 6)));
            style.Setters.Add(new Setter(HorizontalContentAlignmentProperty, alignment));
            style.Setters.Add(new Setter(VerticalContentAlignmentProperty, VerticalAlignment.Center));
            style.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(0)));
            return style;
        }
    }
}

internal sealed class SortState
{
    public string? Key { get; set; }
    public bool Descending { get; set; }
}

public sealed record AbsenceSection(ChildAbsences Child, AbsenceTable Table, bool ShowName);

public sealed record AbsenceGridItem(AbsenceRow Row, bool IsDay, bool IsExpanded)
{
    public IReadOnlyDictionary<string, string> Cells { get; } =
        Row.Counters.ToDictionary(pair => pair.Key, pair => AbsenceTable.Format(pair.Value));

    public string ToggleName => Localized.Format(SharedStrings.AbsencesToggleMonth, Row.Title);
}
