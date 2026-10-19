using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Связывает проверку удерживаемого источника с одним устойчивым барьером Return перед существующим координатором сохранения.</summary>
/// <remarks>It neither saves nor owns the borrowed factory/lease. A restart with ReturnStarted recovers the
/// original B13 operation instead of constructing another request. A failed barrier never admits Save.</remarks>
public sealed class UdcReturnAdmissionFactory(IUdcSaveRequestFactory source, FileUdcJobStore.UdcReturnLease lease) : IUdcSaveRequestFactory
{
    /// <inheritdoc />
    public async ValueTask<DocumentSaveRequest> CreateAsync(UdcReturnRequest callback, CancellationToken token)
    {
        var capture = lease.Capture;
        if (capture.ReturnStarted || callback.IntentId != capture.Target.IntentId || callback.ActorId != capture.ActorId ||
            callback.DocumentId != capture.Target.DocumentId || callback.TypeId != capture.Target.PrintedFormId ||
            callback.FileName != capture.Pending.FileName)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        var request = await source.CreateAsync(callback, token).ConfigureAwait(false);
        request.Validate();
        if (request.OperationId != callback.IntentId || request.ActorId != callback.ActorId || request.Intent.DocumentId != callback.DocumentId ||
            request.Intent.PrintedFormId != (callback.TypeId == 0 ? null : (int?)callback.TypeId) ||
            request.Intent.Mode != (callback.TypeId == 0 ? DocumentSaveMode.NewImage : DocumentSaveMode.PrintedForm) ||
            request.Selection.Format != EditingOutputFormat.Tiff || request.Fax is not null)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        await lease.MarkReturnStartedAsync(token).ConfigureAwait(false); return request;
    }
}
