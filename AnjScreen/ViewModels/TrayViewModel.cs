using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media.Imaging;
using AnjScreen.Editing;
using AnjScreen.Models;
using AnjScreen.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnjScreen.ViewModels;

public sealed partial class RecentCaptureViewModel(ArchiveEntry entry, IAsyncRelayCommand<ArchiveEntry?> open) : ObservableObject
{
    /// <summary>Preview width in the menu, in pixels (decoded at twice that for sharp high-DPI menus).</summary>
    public const int ThumbnailWidth = 128;

    [ObservableProperty]
    public partial BitmapSource? Thumbnail { get; set; }

    [ObservableProperty]
    public partial string? SizeText { get; set; }

    public ArchiveEntry Entry { get; } = entry;

    public string Title { get; private set => SetProperty(ref field, value); } = FormatTitle(entry.Id, DateTime.Today);

    public IAsyncRelayCommand<ArchiveEntry?> OpenCommand { get; } = open;

    /// <summary>"Today 09:35:12", "Yesterday 18:02:40" or "2026-12-09 14:20:05".</summary>
    internal static string FormatTitle(string id, DateTime today)
    {
        if (id.Length < 17 || !DateTime.TryParseExact(id[..17], "yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return id;
        }

        string day = time.Date == today ? "Today"
            : time.Date == today.AddDays(-1) ? "Yesterday"
            : time.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture);
        return $"{day} {time:HH:mm:ss}";
    }

    internal void RefreshTitle(DateTime today) => Title = FormatTitle(Entry.Id, today);
}

/// <summary>Notification-area icon and its menu.</summary>
public sealed partial class TrayViewModel : ObservableObject
{
    private const int RecentCount = 10;

    private readonly ICaptureCoordinator _coordinator;
    private readonly ICaptureArchive _archive;
    private readonly IEditorWindowService _editors;
    private readonly IDialogService _dialogs;
    private readonly ISettingsService _settings;
    private readonly IColorPickerService _picker;
    private readonly ISettingsWindowService _settingsWindow;
    private readonly IThumbnailService _thumbnails;
    private readonly IHistoryWindowService _historyWindow;

    public TrayViewModel(
        ICaptureCoordinator coordinator,
        ICaptureArchive archive,
        IEditorWindowService editors,
        IDialogService dialogs,
        ISettingsService settings,
        IColorPickerService picker,
        ISettingsWindowService settingsWindow,
        IHistoryWindowService historyWindow,
        IThumbnailService thumbnails)
    {
        _thumbnails = thumbnails;
        _historyWindow = historyWindow;
        _picker = picker;
        _settingsWindow = settingsWindow;
        _coordinator = coordinator;
        _archive = archive;
        _editors = editors;
        _dialogs = dialogs;
        _settings = settings;
        _archive.EntriesChanged += (_, _) => RefreshRecent();
        _settings.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(CaptureRegionGesture));
            OnPropertyChanged(nameof(CaptureFullScreenGesture));
            OnPropertyChanged(nameof(PickColorGesture));
            OnPropertyChanged(nameof(ToolTipText));
            RefreshRecent();
        };
        RefreshRecent();
    }

    public ObservableCollection<RecentCaptureViewModel> Recent { get; } = [];

    internal void RefreshRecentTitles(DateTime today)
    {
        foreach (var item in Recent)
        {
            item.RefreshTitle(today);
        }
    }

    [ObservableProperty]
    public partial bool HasRecent { get; set; }

    public string CaptureRegionGesture => _settings.Current.CaptureRegionHotkey?.ToString() ?? string.Empty;

    public string CaptureFullScreenGesture => _settings.Current.CaptureFullScreenHotkey?.ToString() ?? string.Empty;

    public string PickColorGesture => _settings.Current.PickColorHotkey?.ToString() ?? string.Empty;

    public string ToolTipText => _settings.Current.CaptureRegionHotkey is { } hotkey
        ? $"AnjScreen — press {hotkey} to capture"
        : "AnjScreen";

    [RelayCommand]
    private void RefreshRecent()
    {
        Recent.Clear();
        foreach (var entry in _archive.GetRecent(RecentCount))
        {
            Recent.Add(new RecentCaptureViewModel(entry, OpenRecentCommand));
        }

        HasRecent = Recent.Count > 0;
        _ = LoadThumbnailsAsync([.. Recent]);
    }

    /// <summary>Fills in previews one by one; the menu shows each as soon as it is ready.</summary>
    internal async Task LoadThumbnailsAsync(IReadOnlyList<RecentCaptureViewModel> items)
    {
        foreach (var item in items)
        {
            string path = File.Exists(item.Entry.ImagePath) ? item.Entry.ImagePath : item.Entry.OriginalPath;
            if (await _thumbnails.GetAsync(path, RecentCaptureViewModel.ThumbnailWidth * 2) is { } thumbnail)
            {
                item.Thumbnail = thumbnail.Image;
                item.SizeText = thumbnail.SizeText;
            }
        }
    }

    [RelayCommand]
    private void CaptureRegion() => _coordinator.StartRegionCapture();

    [RelayCommand]
    private Task CaptureFullScreen() => _coordinator.CaptureFullScreenAsync();

    [RelayCommand]
    private void PickColor()
    {
        if (!_coordinator.IsOverlayOpen)
        {
            _picker.StartPick();
        }
    }

    [RelayCommand]
    private void OpenSettings() => _settingsWindow.Show();

    [RelayCommand]
    private void OpenHistory() => _historyWindow.Show();

    [RelayCommand]
    private Task OpenRecent(ArchiveEntry? entry) =>
        entry is null ? Task.CompletedTask : _editors.OpenPathAsync(entry.ProjectFolder);

    [RelayCommand]
    private async Task OpenCapture()
    {
        string? path = _dialogs.PickOpenImagePath(_archive.Root);
        if (path is not null)
        {
            await _editors.OpenPathAsync(path);
        }
    }

    [RelayCommand]
    private void OpenCaptureFolder()
    {
        Directory.CreateDirectory(_archive.Root);
        _dialogs.RevealInExplorer(_archive.Root);
    }

    [RelayCommand]
    private async Task Exit()
    {
        await _coordinator.CloseOverlayAsync();
        await _editors.FlushAllAsync();
        Application.Current.Shutdown();
    }
}
