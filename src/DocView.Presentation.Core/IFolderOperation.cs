using System.ComponentModel;

namespace DocView.Presentation.Core;

/// <summary>Observable lifecycle shared by owned folder confirmation/edit views; all calls belong to the presentation context.</summary>
/// <remarks>One operation owns its write task. Dispose cancels and drains it; the folder controller then reconciles state.</remarks>
public interface IFolderOperation : INotifyPropertyChanged, IAsyncDisposable
{
    /// <summary>One write is in flight; repeated confirmation cannot start a second.</summary>
    bool IsBusy { get; }
    /// <summary>An uncertain/rejected write needs a fresh workspace before another attempt.</summary>
    bool RequiresRefresh { get; }
    /// <summary>The view may close because the confirmed operation is complete.</summary>
    bool IsComplete { get; }
    /// <summary>Safe inline status; no raw driver message or private data.</summary>
    string Error { get; }
}
