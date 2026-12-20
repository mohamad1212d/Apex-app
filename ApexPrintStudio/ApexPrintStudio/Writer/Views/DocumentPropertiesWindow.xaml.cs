using System.Windows;
using ApexPrintStudio.Helpers;
using ApexPrintStudio.Models;

namespace ApexPrintStudio.Writer.Views;

public partial class DocumentPropertiesWindow : Window
{
    private readonly WriterDocumentMetadata _metadata;

    public DocumentPropertiesWindow(WriterDocumentMetadata metadata, bool isDarkTheme = true)
    {
        _metadata = metadata;
        InitializeComponent();
        TitleBox.Text = metadata.Title;
        AuthorBox.Text = metadata.Author;
        SubjectBox.Text = metadata.Subject;
        KeywordsBox.Text = metadata.Keywords;
        Loaded += (_, _) =>
        {
            WindowTitleBarHelper.ApplyTheme(this, isDarkTheme);
            TitleBox.Focus();
        };
    }

    private void OnSaveClicked(object sender, RoutedEventArgs e)
    {
        _metadata.Title = TitleBox.Text.Trim();
        _metadata.Author = AuthorBox.Text.Trim();
        _metadata.Subject = SubjectBox.Text.Trim();
        _metadata.Keywords = KeywordsBox.Text.Trim();
        _metadata.ModifiedUtc = DateTime.UtcNow;
        DialogResult = true;
    }
}
