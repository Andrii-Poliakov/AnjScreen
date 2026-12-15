using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media.Imaging;
using AnjScreen.Editing;
using AnjScreen.Rendering;
using AnjScreen.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace AnjScreen.ViewModels;

/// <summary>One capture in the history grid.</summary>
public sealed partial class HistoryItemViewModel(ArchiveEntry entry) : ObservableObject
{
    public ArchiveEntry Entry { get; private set; } = entry;

    /// <summary>When the capture was taken, from its archive name (falls back to the folder date).</summary>
    public DateTime Taken { get; } = ParseTaken(entry);

    public string Title => Taken.ToString("g", CultureInfo.CurrentCulture);

    [ObservableProperty]
    public partial BitmapSource? Thumbnail { get; set; }

    /// <summary>Pixel size of the image, read with the thumbnail.</summary>
    [ObservableProperty]
    public partial string? SizeText { get; set; }

    internal void Update(ArchiveEntry entry) => Entry = entry;

    private static DateTime ParseTaken(ArchiveEntry entry) =>
        entry.Id.Length >= 17 && DateTime.TryParseExact(entry.Id[..17], "yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var taken)
            ? taken
            : entry.Created.LocalDateTime;
}

/// <summary>
/// The history window: every capture in the history folder as a thumbnail, newest first, to open, copy, show
/// in Explorer or delete (to the Recycle Bin).
/// </summary>
public sealed partial class HistoryViewModel : ObservableObject
{
    /// <summary>Thumbnail width in pixels (decoded at this size to save memory).</summary>
    public const int ThumbnailWidth = 240;

    private readonly ICaptureArchive _archive;
    private readonly IEditorWindowService _editors;
    private readonly IClipboardService _clipboard;
    private readonly IDialogService _dialogs;
    private readonly IThumbnailService _thumbnails;
    private readonly ILogger<HistoryViewModel> _logger;
    private Task? _refresh;
    private bool _refreshAgain;

    public HistoryViewModel(
        ICaptureArchive archive,
        IEditorWindowService editors,
        IClipboardService clipboard,
        IDialogService dialogs,
        IThumbnailService thumbnails,
        ILogger<HistoryViewModel> logger)
    {
        _thumbnails = thumbnails;
        _archive = archive;
        _editors = editors;
        _clipboard = clipboard;
        _dialogs = dialogs;
        _logger = logger;
        _archive.EntriesChanged += OnEntriesChanged;
    }

    public ObservableCollection<HistoryItemViewModel> Items { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand), nameof(CopyCommand), nameof(ShowInFolderCommand), nameof(DeleteCommand))]
    public partial HistoryItemViewModel? SelectedItem { get; set; }

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    public string FolderText => _archive.Root;

    public string CountText => Items.Count == 1 ? "1 capture" : $"{Items.Count} captures";

    public bool IsEmpty => Items.Count == 0;

    /// <summary>Stops listening for archive changes (when the window closes).</summary>
    public void Detach() => _archive.EntriesChanged -= OnEntriesChanged;

    /// <summary>Re-reads the history folder. Existing items keep their thumbnails unless the image changed.</summary>
    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (_refresh is { IsCompleted: false } running)
        {
            // A refresh is already running (an auto-save, say): it runs once more, and this call waits for that.
            _refreshAgain = true;
            await running;
            return;
        }

        _refresh = RefreshUntilCurrentAsync();
        await _refresh;
    }

    private async Task RefreshUntilCurrentAsync()
    {
        do
        {
            _refreshAgain = false;
            await RefreshOnceAsync();
        }
        while (_refreshAgain);
    }

    private async Task RefreshOnceAsync()
    {
        var entries = await Task.Run(() => _archive.GetRecent(int.MaxValue));
        var existing = Items.ToDictionary(i => i.Entry.ProjectFolder, StringComparer.OrdinalIgnoreCase);
        var selected = SelectedItem?.Entry.ProjectFolder;

        var updated = new List<HistoryItemViewModel>(entries.Count);
        foreach (var entry in entries)
        {
            if (existing.TryGetValue(entry.ProjectFolder, out var item))
            {
                item.Update(entry);
            }
            else
            {
                item = new HistoryItemViewModel(entry);
            }

            updated.Add(item);
        }

        // Rebuild in order (newest first) without replacing the collection the view is bound to.
        Items.Clear();
        foreach (var item in updated)
        {
            Items.Add(item);
        }

        SelectedItem = selected is null ? null : Items.FirstOrDefault(i => string.Equals(i.Entry.ProjectFolder, selected, StringComparison.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(FolderText));

        foreach (var item in updated)
        {
            await LoadThumbnailAsync(item);
        }
    }

    private async Task LoadThumbnailAsync(HistoryItemViewModel item)
    {
        string path = File.Exists(item.Entry.ImagePath) ? item.Entry.ImagePath : item.Entry.OriginalPath;
        if (await _thumbnails.GetAsync(path, ThumbnailWidth) is { } thumbnail)
        {
            item.Thumbnail = thumbnail.Image;
            item.SizeText = thumbnail.SizeText;
        }
    }

    private bool HasTarget(HistoryItemViewModel? item) => (item ?? SelectedItem) is not null;

    [RelayCommand(CanExecute = nameof(HasTarget))]
    private async Task OpenAsync(HistoryItemViewModel? item)
    {
        if ((item ?? SelectedItem) is not { } target)
        {
            return;
        }

        await _editors.OpenPathAsync(target.Entry.ProjectFolder);
    }

    [RelayCommand(CanExecute = nameof(HasTarget))]
    private async Task CopyAsync(HistoryItemViewModel? item)
    {
        if ((item ?? SelectedItem) is not { } target)
        {
            return;
        }

        try
        {
            string path = File.Exists(target.Entry.ImagePath) ? target.Entry.ImagePath : target.Entry.OriginalPath;
            var image = ImageEncoder.Load(await File.ReadAllBytesAsync(path));
            StatusMessage = await _clipboard.SetImageAsync(image)
                ? $"Copied {target.Title}."
                : "The clipboard is busy. Try again.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        {
            _logger.LogWarning(ex, "Could not copy {Id}.", target.Entry.Id);
            StatusMessage = $"Could not read this capture: {ex.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(HasTarget))]
    private void ShowInFolder(HistoryItemViewModel? item)
    {
        if ((item ?? SelectedItem) is { } target)
        {
            _dialogs.RevealInExplorer(File.Exists(target.Entry.ImagePath) ? target.Entry.ImagePath : target.Entry.ProjectFolder);
        }
    }

    [RelayCommand(CanExecute = nameof(HasTarget))]
    private async Task DeleteAsync(HistoryItemViewModel? item)
    {
        if ((item ?? SelectedItem) is not { } target)
        {
            return;
        }

        if (_editors.IsOpen(target.Entry))
        {
            StatusMessage = "This capture is open in an editor. Close the editor first.";
            return;
        }

        if (!_dialogs.Confirm($"Move the capture from {target.Title} to the Recycle Bin?\n\nThis removes the image and its editable drawings. You can restore them from the Recycle Bin."))
        {
            return;
        }

        if (!await _archive.DeleteAsync(target.Entry))
        {
            StatusMessage = "Could not move it to the Recycle Bin. Is the file open in another program?";
            return;
        }

        int index = Items.IndexOf(target);
        Items.Remove(target);
        if (Items.Count > 0)
        {
            SelectedItem = Items[Math.Clamp(index, 0, Items.Count - 1)];
        }

        StatusMessage = $"Moved {target.Title} to the Recycle Bin.";
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand]
    private void OpenFolder()
    {
        if (Directory.Exists(_archive.Root))
        {
            _dialogs.RevealInExplorer(_archive.Root);
        }
        else
        {
            StatusMessage = "The history folder does not exist yet; it is created with the first capture.";
        }
    }

    private async void OnEntriesChanged(object? sender, EventArgs e)
    {
        try
        {
            await RefreshAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "History refresh failed.");
        }
    }
}
