using System.ComponentModel;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Presentation contract shared by the modeless create/rename name-entry window; no WPF or provider types.</summary>
/// <remarks>The owning window calls on its UI context, awaits saves and disposes the editor on close.</remarks>
public interface IFolderNameEditor : INotifyPropertyChanged, IAsyncDisposable
{
    /// <summary>Initial text for the user; never updated by navigation in the owner window.</summary>
    string InitialName { get; }
    /// <summary>One write is in flight; duplicate submissions must not start another.</summary>
    bool IsBusy { get; }
    /// <summary>An uncertain/rejected write requires a workspace reload before retrying.</summary>
    bool RequiresRefresh { get; }
    /// <summary>Confirmed creation/rename result; null until successful commit.</summary>
    WorkFolder? SavedFolder { get; }
    /// <summary>The window may close after a successful save or an unchanged rename.</summary>
    bool IsComplete { get; }
    /// <summary>Safe inline validation/error text.</summary>
    string Error { get; }
    /// <summary>Owns one save; closing cancels and observes it before releasing resources.</summary>
    Task SaveAsync(string input);
}
