namespace DocView.Presentation.Wpf;

/// <summary>Одно зафиксированное действующее назначение основного окна, а не команда, перенаправляемая через текущий выбор.</summary>
internal sealed record DocumentOpenTarget60(string Caption, Func<bool> IsAvailable, Func<Task> OpenAsync);

/// <summary>Независимые действия кандидатов, предоставленные разрешённым владельцем диалога.</summary>
internal sealed record CandidateMenuActions60(Func<int, bool> CanShow,
    Func<int, Task> ShowAsync, Func<int, Task> RightsAsync);
