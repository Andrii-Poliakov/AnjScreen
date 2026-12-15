using System.ComponentModel;
using AnjScreen.Editing;
using AnjScreen.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnjScreen.ViewModels;

/// <summary>
/// "Screenshot not saved": shown when writing a capture fails. The capture stays in memory (it can
/// still be copied); the user can retry, or save it to another folder.
/// </summary>
public sealed partial class SaveErrorViewModel : ObservableObject
{
    private readonly ICaptureArchive _archive;
    private readonly IDialogService _dialogs;
    private readonly ISettingsService _settings;

    public SaveErrorViewModel(DocumentSession session, ICaptureArchive archive, IDialogService dialogs, ISettingsService settings)
    {
        Session = session;
        _archive = archive;
        _dialogs = dialogs;
        _settings = settings;
        Session.PropertyChanged += OnSessionPropertyChanged;
    }

    public DocumentSession Session { get; }

    public string Heading => $"Screenshot {Session.Document.Id} was not saved";

    /// <summary>The error, including the path that could not be written.</summary>
    public string Message => Session.SaveError ?? string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand), nameof(ChooseFolderCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    /// <summary>Raised when the window should close (saved, or dismissed).</summary>
    public event EventHandler? CloseRequested;

    /// <summary>The history folder the failing write went to.</summary>
    public string FailingFolder => Session.Entry is { } entry ? Path.GetDirectoryName(entry.ImagePath)! : _archive.Root;

    public void Detach() => Session.PropertyChanged -= OnSessionPropertyChanged;

    private bool CanAct() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task Retry()
    {
        IsBusy = true;
        StatusMessage = "Saving…";
        try
        {
            if (await _archive.SaveNowAsync(Session))
            {
                CloseRequested?.Invoke(this, EventArgs.Empty);
                return;
            }

            StatusMessage = "Still not saved.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task ChooseFolder()
    {
        string? folder = _dialogs.PickFolder(null);
        if (folder is null)
        {
            return;
        }

        string failing = FailingFolder;
        IsBusy = true;
        StatusMessage = "Saving…";
        try
        {
            if (!await _archive.SaveToFolderAsync(Session, folder))
            {
                StatusMessage = "Not saved there either. Choose another folder or retry.";
                return;
            }

            // The history folder itself was the problem: new captures go to the folder that works.
            if (SamePath(failing, _settings.Current.CaptureFolder))
            {
                await _settings.SaveAsync(_settings.Current with { CaptureFolder = folder });
            }

            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Dismiss() => CloseRequested?.Invoke(this, EventArgs.Empty);

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DocumentSession.SaveError):
                OnPropertyChanged(nameof(Message));
                break;
            case nameof(DocumentSession.Entry):
                OnPropertyChanged(nameof(Heading));
                break;
        }
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);
}
