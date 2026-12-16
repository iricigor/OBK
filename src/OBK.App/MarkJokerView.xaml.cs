using System.Windows;
using System.Windows.Controls;
using OBK.Core;

namespace OBK.App;

public partial class MarkJokerView : UserControl
{
    public MarkJokerView() => InitializeComponent();

    private void ResetJoker(object sender, RoutedEventArgs e) => (DataContext as MarkJoker)?.Reset();
}
