using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Внутренний получатель передаваемого заимствования; эту границу владения реализует только владелец подготовки сохранения.</summary>
/// <remarks>Called on the editing consumer immediately after new native output creation. Retention precedes
/// validation/recheck so cancellation or failure cannot lose the candidate. Borrowed session sources are rejected
/// before this call. The receiver performs only a short ownership registration, no IO or UI callbacks.</remarks>
internal interface IDocumentSaveArtifactReceiver
{
    /// <summary>Удерживает новое заимствование до доказанного прерывания или подтверждённого завершения необходимого сохранения.</summary>
    void Retain(IEditingArtifactLease lease);
    /// <summary>Передаёт отдельного кандидата остатка до проверки; очистка первого сохранения не может его освободить.</summary>
    void RetainRemainder(IEditingArtifactLease lease);
    /// <summary>Публикует оба проверенных результата после повторной проверки полномочий источника.</summary>
    void SealRemainder(IEditingArtifactLease lease, DocumentSaveArtifact selected, DocumentSaveArtifact remainder);
}

/// <summary>Передаёт результат, связанный с версией, только через реестр в одной очереди со всеми правками и закрытиями.</summary>
internal sealed record PrepareEditingSave(DocumentSaveRequest Request, IDocumentSaveArtifactReceiver Receiver) : EditingRequest, IEditingRevisionRequest
{
    /// <summary>Зафиксированная версия графа, проверяемая существующей очередью до начала подготовки.</summary>
    public long ExpectedRevision => Request.Source switch
    {
        EditingDocumentSaveSource archive => archive.GraphRevision,
        EditedAcquiredFaxDocumentSaveSource acquisition => acquisition.GraphRevision,
        _ => throw new InvalidOperationException("Save preparation requires a captured editing revision.")
    };
}

public sealed partial class DocumentEditingSession
{
    /// <summary>Постоянный идентификатор закрытого черновика; не архивный идентификатор, версия SQL и не токен файловой системы.</summary>
    public Guid DraftId => renditionOwner;

    /// <summary>Подготавливает независимо принадлежащий артефакт сохранения, пока единственный обработчик заимствует исходный граф и источники.</summary>
    /// <remarks>Called only after registry reservation and the ordinary current-authorization recheck.
    /// The recipient immediately owns new output, including failed/cancelled candidates. No session source or
    /// borrowed PreparedOutput is transferred; dirty/history/revision remain untouched. Further edits after
    /// completion cannot mutate the sealed output or authorize checkpointing their newer graph revision.</remarks>
    private async Task<IEditingArtifactLease> PrepareSaveOutputAsync(PrepareEditingSave action, CancellationToken token)
    {
        action.Request.Validate();
        if (action.Request.Source is EditedAcquiredFaxDocumentSaveSource edited && sourceAuthority.Acquisition is { } acquisition && access is null)
        {
            if (edited.DraftId != DraftId || edited.GraphRevision != graph.Revision ||
                !DocumentAcquisitionEditingOwners.SameSource(edited.Acquisition, acquisition))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        }
        else if (access is null || action.Request.Source is not EditingDocumentSaveSource source || source.DraftId != DraftId ||
            source.Baseline.Origin != access.Origin || source.Baseline.Image != access.Image ||
            !source.Baseline.Properties.HasSameRevision(access.Properties) || source.GraphRevision != graph.Revision)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        if (access is { } archived && (archived.Properties.Signatures.IsDefault ||
            archived.Properties.Signatures.Any(signature => signature.ImageId == archived.Image.ImageId)) ||
            provider is not IEditingArtifactOutputPreparer outputs)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        var snapshot = Capture().Graph;
        var split = action.Request.Selection.RetainPageRemainder ? DocumentSaveGraphPolicy.CaptureSplit(snapshot, action.Request.Selection) : null;
        if (split is { Remainder: null }) throw new DocumentSaveOperationException(DocumentSaveIssue.ReviewRequired);
        var captured = split?.Selected ?? DocumentSaveGraphPolicy.Capture(snapshot, action.Request.Selection);
        var expected = captured.Pages.Select(page => EditingOutputGeometryPolicy.For(page, captured.Format)).ToImmutableArray();
        var candidate = await outputs.PrepareNativeOutputAsync(captured, artifacts.Values.ToImmutableArray(), token).ConfigureAwait(false);
        if (candidate is null || artifacts.Values.Any(lease => ReferenceEquals(lease, candidate)) ||
            preparedArtifacts.Any(lease => ReferenceEquals(lease, candidate)))
            throw new InvalidDataException("Save preparation returned no new transferable output.");
        action.Receiver.Retain(candidate); // Владение сохраняется при любой последующей ошибке проверки, повторной проверки или отмены.
        ValidateArtifact(candidate);
        if (candidate.Bytes > 1024L * 1024 * 1024 || candidate.PreferredOutput != captured.Format ||
            candidate.NativePages.Length != captured.Pages.Length || artifacts.ContainsKey(candidate.Id) ||
            preparedArtifacts.Any(lease => lease.Id == candidate.Id))
            throw new InvalidDataException("Save output differs from its captured editing graph.");
        for (int index = 0; index < expected.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            if (!EditingOutputGeometry.MatchesPrepared(candidate.NativePages[index], expected[index], captured.Format))
                throw new InvalidDataException("Save output geometry differs from its captured editing graph.");
        }
        IEditingArtifactLease? remainder = null;
        if (split?.Remainder is { } remaining)
        {
            remainder = await outputs.PrepareNativeOutputAsync(remaining, artifacts.Values.ToImmutableArray(), token).ConfigureAwait(false);
            if (remainder is null || ReferenceEquals(remainder, candidate) || artifacts.Values.Any(lease => ReferenceEquals(lease, remainder)) ||
                preparedArtifacts.Any(lease => ReferenceEquals(lease, remainder)))
                throw new InvalidDataException("Remainder preparation returned no independent output.");
            action.Receiver.RetainRemainder(remainder);
            ValidateArtifact(remainder);
            if (remainder.Bytes > 1024L * 1024 * 1024 || remainder.Id == candidate.Id || artifacts.ContainsKey(remainder.Id) ||
                preparedArtifacts.Any(lease => lease.Id == remainder.Id) || remainder.PreferredOutput != remaining.Format ||
                remainder.NativePages.Length != remaining.Pages.Length)
                throw new InvalidDataException("Remainder differs from the captured included-page complement.");
            for (int index = 0; index < remaining.Pages.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var geometry = EditingOutputGeometryPolicy.For(remaining.Pages[index], remaining.Format);
                if (!EditingOutputGeometry.MatchesPrepared(remainder.NativePages[index], geometry, remaining.Format))
                    throw new InvalidDataException("Remainder geometry differs from the captured graph.");
            }
        }
        var confirmed = await sourceAuthority.RecheckAsync(token).ConfigureAwait(false); token.ThrowIfCancellationRequested();
        if (confirmed != DocumentEditingAvailability.Available)
        {
            availability = confirmed;
            throw new DocumentSaveOperationException(confirmed == DocumentEditingAvailability.Denied ?
                DocumentSaveIssue.Denied : DocumentSaveIssue.Conflict);
        }
        if (remainder is not null)
            action.Receiver.SealRemainder(remainder,
                new(candidate.Id, candidate.PreferredOutput, candidate.NativePages.Length, candidate.Bytes, candidate.Sha256),
                new(remainder.Id, remainder.PreferredOutput, remainder.NativePages.Length, remainder.Bytes, remainder.Sha256));
        return candidate;
    }
}
