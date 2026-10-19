using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Presentation.Core;

/// <summary>Общая проверка черновика перед переходом для действий рабочего пространства рядом с деревом, таблицей и вариантами.</summary>
public sealed partial class ArchiveWorkspaceViewModel
{
    private Func<CancellationToken, Task<bool>>? navigationGuard;
    private ILogger navigationLogger = NullLogger.Instance;
    private readonly CancellationTokenSource navigationLifetime = new();
    private Task<bool>? navigationReview;
    /// <summary>Истина только во время проверки зафиксированного перехода; поздние щелчки не ставят устаревшую навигацию в очередь.</summary>
    public bool IsPreparingNavigation { get; private set; }
    /// <summary>Монотонный сигнал отказа для восстановления контейнера дерева без второго запроса навигации.</summary>
    public long NavigationRefusalVersion { get; private set; }

    /// <summary>Однократно устанавливает независимую защиту основного встроенного редактора до начала интерактивной навигации.</summary>
    /// <remarks>The callback must resolve/drain its own draft before returning true. No guard preserves the existing
    /// readonly workspace contract. Errors are observed, sanitized and refused before selection or media are cleared.</remarks>
    public void ConfigureNavigationGuard(Func<CancellationToken, Task<bool>> guard, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(guard); ArgumentNullException.ThrowIfNull(logger);
        if (navigationGuard is not null || closed) throw new InvalidOperationException("Navigation guard is already configured or closed.");
        navigationGuard = guard; navigationLogger = logger;
    }

    /// <summary>Проверяет перед действием смены контекста, сохраняя текущее выделение при отмене, ошибке и устаревшем завершении.</summary>
    /// <remarks>Called/awaited on the presentation context by workspace navigation and main-window work/folder actions.
    /// One review is admitted; its two-minute deadline and disposal cancellation are owned here. Provider permission
    /// checks remain mandatory after approval. External revocation does not wait for this user interaction.</remarks>
    public Task<bool> PrepareNavigationAsync(CancellationToken token = default)
    {
        if (closed || token.IsCancellationRequested || IsPreparingNavigation) return Task.FromResult(false);
        if (navigationGuard is null) return Task.FromResult(true);
        return navigationReview = ReviewNavigationAsync(token);
    }

    private async Task<bool> ReviewNavigationAsync(CancellationToken token)
    {
        long revision = selectionRevision; var origin = ReadContext; bool accepted = false;
        IsPreparingNavigation = true; Publish();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token, navigationLifetime.Token);
        try
        {
            bool allowed = await navigationGuard!(linked.Token);
            accepted = allowed && !linked.IsCancellationRequested && !closed && revision == selectionRevision && origin == ReadContext;
            return accepted;
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested) { return false; }
        catch (Exception error)
        {
            navigationLogger.LogWarning("Workspace draft review failed with {ExceptionType}", error.GetType().Name);
            selectionError = "Переход не выполнен. Текущий документ и черновик сохранены."; return false;
        }
        finally { if (!accepted) NavigationRefusalVersion++; IsPreparingNavigation = false; if (!closed) Publish(); }
    }

    /// <summary>Разрешает текущий черновик до того, как подтверждённая запись настроек заменит контекст каталога или работы.</summary>
    public async Task SaveCatalogPreferencesAsync(CatalogPreferences next, CatalogPreferences? expected)
    {
        if (closed || Catalog.IsWriting || Search?.IsWriting == true || !await PrepareNavigationAsync()) return;
        work.DeactivateReadContext();
        if (display is not null) Catalog.ConfigureSort(display.Profile(DocView.Application.DocumentListStyle.Catalog).Sort);
        await Catalog.SavePreferencesAsync(next, expected); ShowCatalogState();
    }

    /// <summary>Ожидает уже принадлежащую ему проверку до освобождения заимствованных контроллеров рабочего пространства.</summary>
    private async Task CloseNavigationAsync()
    {
        navigationLifetime.Cancel();
        try { if (navigationReview is not null) await navigationReview; }
        finally { navigationLifetime.Dispose(); navigationGuard = null; }
    }
}
