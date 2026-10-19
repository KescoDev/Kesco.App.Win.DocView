using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Зафиксированные проверенные настройки одного документа; подтверждение не подставляет новые назначения или версию.</summary>
public sealed record EditorOutputOptionsIntent(long Revision, ImmutableArray<Guid> Pages, EditingOutputOptions Options);

/// <summary>Независимое подключение исходного действия «Применить к страницам», отдельное от собственной подготовки и архивного сохранения.</summary>
public sealed partial class DocumentEditorViewModel
{
    /// <summary>Фиксирует сохранённый снимок одного пакета как одно отменяемое действие страниц и формата через наблюдаемую очередь владельца.</summary>
    public AsyncUiCommand ApplyOutputOptionsCommand { get; private set; } = null!;

    private void InitializeOutputOptionsCommand()
    {
        ApplyOutputOptionsCommand = Command(parameter =>
        {
            var intent = (EditorOutputOptionsIntent)parameter!;
            return new ApplyEditingOutputOptions(intent.Pages, intent.Revision, intent.Options);
        }, parameter => parameter is EditorOutputOptionsIntent intent && intent.Options is { HasChoices: true } &&
            !intent.Pages.IsDefault && State?.Graph.Revision == intent.Revision &&
            IsCurrentOutputOptionsRevision(intent.Revision) &&
            intent.Pages.Length <= DocumentEditingState.MaximumPages &&
            (intent.Options.HasPageChoices ? intent.Pages.Length > 0 : true));
    }

    /// <summary>Однократно фиксирует выбранные или все включённые идентификаторы до открытия локального диалога применения.</summary>
    /// <remarks>Only format needs no page list. Selected excluded rows are not silently discarded; Domain refuses
    /// them atomically. The dialog changes only Options on this immutable capture; OK must not recapture IDs/revision.
    /// This model stores no cross-document/UI path and grants no authority from its snapshot.</remarks>
    public EditorOutputOptionsIntent CaptureOutputOptions(EditingOutputOptions options, bool allIncludedPages)
    {
        ArgumentNullException.ThrowIfNull(options); options.Validate();
        if (!CanEdit || State is not { } state || projection is not { } current || !IsCurrentOutputOptionsRevision(state.Graph.Revision))
            throw new InvalidOperationException("Output settings scope is unavailable.");
        var targets = !options.HasPageChoices ? ImmutableArray<Guid>.Empty : allIncludedPages ? current.Included : Selected();
        if (options.HasPageChoices && targets.IsEmpty) throw new InvalidOperationException("No output settings pages selected.");
        return new(state.Graph.Revision, targets, options);
    }
    /// <summary>Немедленно отклоняет позднее отражение состояния до превращения прежнего показанного диалога настроек в доступное действие.</summary>
    private bool IsCurrentOutputOptionsRevision(long revision)
    {
        if (IsClosed || lifetime.IsCancellationRequested || view.DraftOwner.Lifetime.IsCancellationRequested) return false;
        var current = view.Subscription.Current;
        return !current.IsClosed && current.State.Availability == DocumentEditingAvailability.Available && current.State.Graph.Revision == revision;
    }
    /// <summary>Немедленная проверка отражённого и опубликованного идентификатора зафиксированной области меню; не даёт полномочий базы данных.</summary>
    /// <remarks>The platform View uses this to disable a stale open menu before invoking existing owner-checked commands.</remarks>
    public bool IsRevisionCurrent(long revision) => State?.Graph.Revision == revision && IsCurrentOutputOptionsRevision(revision);
}
