using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

internal sealed record PrepareEditingDownload(EditingDownloadPreparation Owner) : EditingRequest, IEditingRevisionRequest
{
    public long ExpectedRevision => Owner.Source.GraphRevision;
}

public sealed partial class DocumentEditingSession
{
    // Called only by the sole editing consumer after its ordinary source-authority recheck.
    private async Task<IEditingArtifactLease> PrepareDownloadOutputAsync(EditingDownloadPreparation owner, CancellationToken token)
    {
        var source = owner.Source;
        if (access is null || source.DraftId != DraftId || source.GraphRevision != graph.Revision ||
            source.Baseline.Origin != access.Origin || source.Baseline.Image != access.Image ||
            !source.Baseline.Properties.HasSameRevision(access.Properties) || owner.Selection.RetainPageRemainder)
            throw new DocumentContentException("Редакция изображения изменилась. Откройте сохранение заново.");
        if (access.Properties.Signatures.IsDefault || access.Properties.Signatures.Any(value => value.ImageId == access.Image.ImageId) ||
            provider is not IEditingArtifactOutputPreparer preparer)
            throw new DocumentContentException("Подготовка текущей редакции недоступна.");
        var captured = DocumentSaveGraphPolicy.Capture(Capture().Graph, owner.Selection);
        var expected = captured.Pages.Select(page => EditingOutputGeometryPolicy.For(page, captured.Format)).ToImmutableArray();
        var candidate = await preparer.PrepareNativeOutputAsync(captured, artifacts.Values.ToImmutableArray(), token).ConfigureAwait(false);
        if (candidate is null || artifacts.Values.Any(value => ReferenceEquals(value, candidate)) ||
            preparedArtifacts.Any(value => ReferenceEquals(value, candidate)))
            throw new InvalidDataException("Download preparation must transfer independent output.");
        owner.Retain(candidate);
        ValidateArtifact(candidate);
        if (candidate.Bytes > 1024L * 1024 * 1024 || candidate.PreferredOutput != captured.Format ||
            candidate.NativePages.Length != captured.Pages.Length || artifacts.ContainsKey(candidate.Id) ||
            preparedArtifacts.Any(value => value.Id == candidate.Id))
            throw new InvalidDataException("Prepared output does not match editor capture.");
        for (int i = 0; i < expected.Length; i++)
            if (!EditingOutputGeometry.MatchesPrepared(candidate.NativePages[i], expected[i], captured.Format))
                throw new InvalidDataException("Prepared output geometry differs from capture.");
        token.ThrowIfCancellationRequested();
        var confirmed = await sourceAuthority.RecheckAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (confirmed != DocumentEditingAvailability.Available)
        { availability = confirmed; throw new DocumentContentException("Исходное изображение изменилось или недоступно."); }
        return candidate;
    }
}
