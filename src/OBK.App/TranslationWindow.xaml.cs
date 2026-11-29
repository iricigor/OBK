using OBK.Core;
using OBK.Core.Localization;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace OBK.App;

public partial class TranslationWindow : Window
{
    private readonly string text;
    public TranslationRequest? Request { get; private set; }

    public TranslationWindow(Window owner, string text)
    {
        this.text = text;
        InitializeComponent();
        Owner = owner;
        TargetLanguage.ItemsSource = MessageTranslation.TargetCodes
            .Select(code => new DisplayOption<string>(code, CultureInfo.GetCultureInfo(code).NativeName)).ToArray();
        TargetLanguage.SelectedValuePath = nameof(DisplayOption<string>.Value);
        TargetLanguage.SelectedValue = LanguageSettings.Code;
        Loaded += (_, _) => CancelButton.Focus();
    }

    private void TargetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TargetLanguage.SelectedItem is not DisplayOption<string> option) return;
        Request = MessageTranslation.Prepare(text, option.Value);
        OpenLabel.Text = Request.RequiresCopy ? SharedStrings.TranslationCopyOpen : SharedStrings.TranslationOpen;
        LongMessageNotice.Visibility = Request.RequiresCopy ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ConfirmClick(object sender, RoutedEventArgs e)
    {
        if (Request is not null) DialogResult = true;
    }

    private void CancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
