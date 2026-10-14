namespace DocView.Presentation.Wpf;

/// <summary>One captured live main-window destination, not a command redirected through current selection.</summary>
internal sealed record DocumentOpenTarget60(string Caption, Func<bool> IsAvailable, Func<Task> OpenAsync);

/// <summary>Independent candidate actions supplied by the authorized dialog owner.</summary>
internal sealed record CandidateMenuActions60(Func<int, bool> CanShow,
    Func<int, Task> ShowAsync, Func<int, Task> RightsAsync);
