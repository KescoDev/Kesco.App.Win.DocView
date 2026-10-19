using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Подготовка рабочего результата средствами формата за границей артефакта, отдельная от серверной публикации.</summary>
/// <remarks>The editing consumer borrows its exact immutable sources and captured graph, after current access
/// and DB-stamp checks. Implementations own bounded jobs, deterministic reader registration, exclusive private
/// targets and failed partial cleanup. A successful call transfers a new sealed lease; failure transfers none.
/// This native-only port has no permission, DB stamp or B13 save authority. Unsupported fidelity must fail
/// explicitly rather than rasterizing, hiding layers or returning old source bytes as successful edited output.
/// It may run on any context and must not block that context; caller awaits its finite cancellable task.</remarks>
public interface IEditingArtifactOutputPreparer
{
    /// <summary>Подготавливает включённые страницы в зафиксированном порядке, не меняя источники и не очищая признак правок.</summary>
    Task<IEditingArtifactLease> PrepareNativeOutputAsync(DocumentEditingSnapshot graph,
        ImmutableArray<IEditingArtifactLease> sources, CancellationToken token);
}

/// <summary>Подготавливает одну точную версию графа в той же ограниченной очереди, что и изменения, без сохранения во внешнее хранилище.</summary>
/// <remarks>The five-minute deadline includes queue waiting. No public file path, output lease ownership or
/// configurable authority arrives from the UI; rejected/stale/empty/unsupported graphs retain the existing draft.</remarks>
public sealed record PrepareEditingOutput(long ExpectedRevision) : EditingRequest, IEditingRevisionRequest;

/// <summary>Непрозрачное подтверждение физической подготовки, связанное с черновиком-владельцем и точной локальной версией графа.</summary>
/// <remarks>The editing session owns and releases the actual lease. Any graph revision/freeze/close invalidates
/// this descriptor. It grants no filesystem/database access, cannot reset dirty and is not a B13 committed receipt.</remarks>
public sealed record EditingPreparedOutput(Guid Id, long GraphRevision, EditingOutputFormat Format, long Bytes, int Pages);
