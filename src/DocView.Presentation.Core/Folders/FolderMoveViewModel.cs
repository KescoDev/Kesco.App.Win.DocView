using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Доступная подпись назначения и постоянный идентификатор из зафиксированной рабочей области диалога перемещения.</summary>
public sealed record FolderDestination(WorkFolderKey Key, string Caption)
{
    /// <summary>Уникальный селектор даже при одинаковых именах соседних узлов.</summary>
    public string AutomationId => $"MoveTarget.{Key.EmployeeId}.{Key.FolderId ?? 0}";
}

/// <summary>Контроллер перемещения MVVM, общий для обычного перетаскивания, перетаскивания с Ctrl и пассивного диалога назначения.</summary>
/// <remarks>
/// Captures the source and candidate targets, excluding its whole subtree and read-only owners. Provider rechecks current state.
/// Presentation context owns all calls. One task at a time; duplicate submissions share it. Dispose cancels/drains the write.
/// A confirmed commit is retained; uncertainty requires workspace reconciliation before a new attempt.
/// </remarks>
public sealed class FolderMoveViewModel : IFolderOperation
{
    private readonly FolderMover mover;
    private readonly CancellationTokenSource lifetime = new();
    private Task active = Task.CompletedTask;
    private Task? disposal;
    private bool disposed;
    /// <summary>Создаёт зафиксированный сеанс перемещения из видимой собственной некорневой папки и достоверного снимка чтения.</summary>
    public FolderMoveViewModel(FolderNode source, IReadOnlyList<FolderNode> roots, FolderMover mover)
    {
        if (!source.CanRename) throw new ArgumentException("Folder cannot be moved.", nameof(source));
        Source = source.Key; Name = source.Name; this.mover = mover;
        var targets = new List<FolderDestination>();
        var pending = new Stack<(FolderNode Node, string Path)>();
        foreach (var root in roots.Reverse()) pending.Push((root, root.Name));
        bool found = false;
        while (pending.TryPop(out var entry))
        {
            if (entry.Node.Key == Source) { found = true; continue; }
            if (!entry.Node.CanCreate || entry.Node.Key.EmployeeId != Source.EmployeeId) continue;
            targets.Add(new(entry.Node.Key, entry.Path));
            foreach (var child in entry.Node.Children.Reverse()) pending.Push((child, entry.Path + " / " + child.Name));
        }
        if (!found) throw new ArgumentException("Source is outside the current workspace.", nameof(source));
        Destinations = targets.AsReadOnly();
    }
    /// <summary>Зафиксированный идентификатор; смена выбора не перенаправляет операцию.</summary>
    public WorkFolderKey Source { get; }
    /// <summary>Зафиксированная подпись источника только для собственного представления.</summary>
    public string Name { get; }
    /// <summary>Собственные назначения вне поддерева источника; корень допустим только для Into.</summary>
    public IReadOnlyList<FolderDestination> Destinations { get; }
    /// <summary>Записанная строка источника, сохраняемая при поздней отмене.</summary>
    public WorkFolder? Result { get; private set; }
    /// <inheritdoc />
    public bool IsBusy { get; private set; }
    /// <inheritdoc />
    public bool RequiresRefresh { get; private set; }
    /// <inheritdoc />
    public bool IsComplete => Result is not null;
    /// <inheritdoc />
    public string Error { get; private set; } = "";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Управляет откликом перетаскивания и доступностью диалога без запросов SQL и запуска записи.</summary>
    public bool CanMoveTo(WorkFolderKey destination, FolderMoveKind kind) => !disposed && !IsBusy && !RequiresRefresh && !IsComplete &&
        new FolderMove(Source, destination, kind).HasValidIdentities && Destinations.Any(x => x.Key == destination);
    /// <summary>Запускает зафиксированное перемещение; недопустимый выбор диалога допускает правку, записи с неизвестным исходом не повторяются.</summary>
    public Task ConfirmAsync(WorkFolderKey destination, FolderMoveKind kind)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (IsBusy) return active;
        if (RequiresRefresh || IsComplete) return Task.CompletedTask;
        if (!CanMoveTo(destination, kind)) { Error = "Выберите допустимую папку назначения."; Changed(); return Task.CompletedTask; }
        IsBusy = true; Error = ""; active = MoveCoreAsync(new(Source, destination, kind)); Changed(); return active;
    }
    /// <summary>Наблюдает каждый исход поставщика и предотвращает неявный повтор после возможно выполненной записи.</summary>
    private async Task MoveCoreAsync(FolderMove move)
    {
        try
        {
            Result = await mover.MoveAsync(move, lifetime.Token);
            if (Result is null) { Error = "Папки изменились или перенос недоступен. Обновите дерево."; RequiresRefresh = true; }
        }
        catch (OperationCanceledException) { Error = "Перенос отменён. Обновите дерево, чтобы проверить результат."; RequiresRefresh = true; }
        catch (FolderWriteException error) { Error = $"Не удалось подтвердить перенос. Обновите дерево. Код: {error.DiagnosticReference}"; RequiresRefresh = true; }
        catch (TimeoutException) { Error = "Время переноса истекло. Обновите дерево перед повтором."; RequiresRefresh = true; }
        catch (Exception) { Error = "Не удалось подтвердить перенос. Обновите дерево перед повтором."; RequiresRefresh = true; }
        finally { IsBusy = false; Changed(); }
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync() { disposed = true; lifetime.Cancel(); await active; lifetime.Dispose(); }
}
