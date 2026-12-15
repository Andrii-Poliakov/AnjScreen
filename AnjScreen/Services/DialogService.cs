using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using AnjScreen.Models;
using Microsoft.Win32;

namespace AnjScreen.Services;

public interface IDialogService
{
    /// <summary>Asks for an export path. Returns null if the user cancelled.</summary>
    string? PickSaveImagePath(string defaultFileName, ImageFileFormat defaultFormat);

    /// <summary>Asks for an image or capture to open. Returns null if the user cancelled.</summary>
    string? PickOpenImagePath(string? initialFolder);

    /// <summary>Asks for a folder. Returns null if the user cancelled.</summary>
    string? PickFolder(string? initialFolder);

    void ShowError(string message);

    /// <summary>Opens Explorer with the file selected, or the folder itself.</summary>
    void RevealInExplorer(string path);

    /// <summary>Opens a link with its default handler (for example an ms-settings: page).</summary>
    void OpenLink(string uri);

    /// <summary>Asks a yes/no question; true for Yes.</summary>
    bool Confirm(string message);
}

public sealed class DialogService : IDialogService
{
    private const string Title = "AnjScreen";

    public string? PickSaveImagePath(string defaultFileName, ImageFileFormat defaultFormat)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save image as",
            FileName = defaultFileName,
            Filter = "PNG image (*.png)|*.png|JPEG image (*.jpg)|*.jpg;*.jpeg|Bitmap image (*.bmp)|*.bmp",
            FilterIndex = defaultFormat switch
            {
                ImageFileFormat.Jpeg => 2,
                ImageFileFormat.Bmp => 3,
                _ => 1,
            },
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };

        return dialog.ShowDialog(ActiveWindow()) == true ? dialog.FileName : null;
    }

    public string? PickOpenImagePath(string? initialFolder)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open image or capture",
            Filter = "Images and captures (*.png;*.jpg;*.jpeg;*.bmp;capture.json)|*.png;*.jpg;*.jpeg;*.bmp;capture.json|All files (*.*)|*.*",
            InitialDirectory = initialFolder is not null && Directory.Exists(initialFolder) ? initialFolder : string.Empty,
        };

        if (ActiveWindow() is { } owner)
        {
            return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
        }

        // The active HWND can be the tray menu popup, which closes while the picker is opening.
        // Give the native picker an owner that lives until the user finishes with it.
        var trayOwner = new Window { ShowInTaskbar = false, ShowActivated = false };
        try
        {
            new WindowInteropHelper(trayOwner).EnsureHandle();
            return dialog.ShowDialog(trayOwner) == true ? dialog.FileName : null;
        }
        finally
        {
            trayOwner.Close();
        }
    }

    public bool Confirm(string message)
    {
        var owner = ActiveWindow();
        var result = owner is not null
            ? MessageBox.Show(owner, message, Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            : MessageBox.Show(message, Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        return result == MessageBoxResult.Yes;
    }

    public void OpenLink(string uri) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();

    public string? PickFolder(string? initialFolder)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose the capture folder",
            InitialDirectory = initialFolder is not null && Directory.Exists(initialFolder) ? initialFolder : string.Empty,
        };

        return dialog.ShowDialog(ActiveWindow()) == true ? dialog.FolderName : null;
    }

    public void ShowError(string message)
    {
        var owner = ActiveWindow();
        if (owner is not null)
        {
            MessageBox.Show(owner, message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        else
        {
            MessageBox.Show(message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public void RevealInExplorer(string path)
    {
        var startInfo = File.Exists(path)
            ? new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
            : new ProcessStartInfo("explorer.exe", $"\"{path}\"");
        startInfo.UseShellExecute = true;
        Process.Start(startInfo);
    }

    private static Window? ActiveWindow() =>
        Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
}
