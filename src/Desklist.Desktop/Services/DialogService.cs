using System.Windows;
using Microsoft.Win32;

namespace Desklist.Desktop.Services;

/// <summary>Keeps file pickers and message boxes out of the view model so it stays testable.</summary>
public interface IDialogService
{
    string? OpenFile(string title, string filter);
    string? SaveFile(string title, string filter, string fileName);
    bool Confirm(string message, string title);
    void Error(string message);
    void CopyText(string text);
}

public sealed class DialogService : IDialogService
{
    public string? OpenFile(string title, string filter)
    {
        var d = new OpenFileDialog { Title = title, Filter = filter };
        return d.ShowDialog() == true ? d.FileName : null;
    }

    public string? SaveFile(string title, string filter, string fileName)
    {
        var d = new SaveFileDialog { Title = title, Filter = filter, FileName = fileName };
        return d.ShowDialog() == true ? d.FileName : null;
    }

    public bool Confirm(string message, string title) =>
        MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    public void Error(string message) => MessageBox.Show(message, "Recapper", MessageBoxButton.OK, MessageBoxImage.Error);

    public void CopyText(string text) => Clipboard.SetText(text);
}
