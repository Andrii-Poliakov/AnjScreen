using System.ComponentModel;
using AnjScreen.Editing;
using AnjScreen.ViewModels;
using AnjScreen.Views;
using Microsoft.Extensions.DependencyInjection;

namespace AnjScreen.Services;

public interface ISaveErrorService
{
    /// <summary>Starts listening for archive write failures.</summary>
    void Start();
}

/// <summary>
/// Shows a small "not saved" window (Retry / Choose another folder) when a capture cannot be written.
/// One window per capture. After the user closes it, it does not come back for the same capture until a
/// save succeeds and a later one fails again, so repeated auto-saves do not nag.
/// </summary>
public sealed class SaveErrorService(IServiceProvider services, ICaptureArchive archive) : ISaveErrorService
{
    private readonly Dictionary<DocumentSession, SaveErrorView> _open = [];
    private readonly HashSet<DocumentSession> _dismissed = [];

    public void Start() => archive.SaveFailed += OnSaveFailed;

    private void OnSaveFailed(object? sender, DocumentSession session)
    {
        if (_open.ContainsKey(session) || _dismissed.Contains(session))
        {
            return; // the open window shows the new message through its binding
        }

        var viewModel = ActivatorUtilities.CreateInstance<SaveErrorViewModel>(services, session);
        var view = new SaveErrorView(viewModel);
        _open[session] = view;
        session.PropertyChanged += OnSessionPropertyChanged;
        view.Closed += (_, _) =>
        {
            _open.Remove(session);
            if (session.SaveError is not null)
            {
                _dismissed.Add(session);
            }
            else
            {
                session.PropertyChanged -= OnSessionPropertyChanged;
            }
        };
        view.Show();
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DocumentSession.SaveError) || sender is not DocumentSession { SaveError: null } session)
        {
            return;
        }

        // Saved after all (an auto-save, Ctrl+S, or the window's own Retry).
        _dismissed.Remove(session);
        session.PropertyChanged -= OnSessionPropertyChanged;
        if (_open.TryGetValue(session, out var view))
        {
            view.Close();
        }
    }
}
