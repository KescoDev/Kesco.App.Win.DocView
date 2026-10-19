using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Реальная управляемая передача Report2005 между рабочим процессом и импортом; родитель перепроверяет фактический источник до и после декодирования формата.</summary>
public sealed class IsolatedElectronicFormPrintRenderer(NativePrintProcess process, ProcessEditingArtifactProvider artifacts,
    IElectronicFormPrintFactsReader reader, string? endpoint, IEnumerable<string> allowedOrigins, ILogger? logger = null)
    : IElectronicFormPrintRenderer
{
    private readonly string[] origins = allowedOrigins.ToArray();
    private readonly ILogger log = logger ?? NullLogger.Instance;
    /// <inheritdoc />
    public async Task<IElectronicFormPrintArtifact> RenderAsync(ElectronicFormPrintFacts facts, ElectronicFormPrintTemplate template, CancellationToken token)
    {
        var command = ElectronicFormPrintPolicy.Report(facts, template, endpoint, origins, Guid.NewGuid(), DateTime.Now);
        ElectronicFormRenderScope? scope = null; IEditingArtifactLease? lease = null;
        string stage = "SourceAdmission";
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(2));
            await RequireAsync(deadline.Token).ConfigureAwait(false);
            scope = new(command, facts.Document.ActorId); stage = "ReportWorker";
            var response = await process.ExecuteAsync(new("eform-report", Actor: facts.Document.ActorId,
                Intent: command.ScopeId, Directory: scope.Directory, ElectronicForm: command), deadline.Token).ConfigureAwait(false);
            if (response.Issue != DeliveryIssue.None || response.ElectronicForm is not { } receipt) throw new DeliveryRefusalException(response.Issue == DeliveryIssue.None ? DeliveryIssue.Invalid : response.Issue);
            receipt.Validate(command, facts.Document.ActorId); ElectronicFormRenderScope.Validate(scope.Directory, command, facts.Document.ActorId);
            stage = "ImmutableImport";
            // Удерживаемый дескриптор исключает гонку пути между проверкой подтверждения и существующим рабочим процессом артефактов с владельцем.
            await using var input = new FileStream(scope.OutputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (input.Length != receipt.Bytes) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            using var registration = artifacts.RegisterHeldImport(input, "TIF");
            lease = await artifacts.OpenImportAsync(registration.Selection, deadline.Token).ConfigureAwait(false);
            if (lease.Bytes != receipt.Bytes || !lease.Sha256.Equals(receipt.Sha256, StringComparison.OrdinalIgnoreCase) ||
                lease.NativePages.Length != receipt.Pages.Length || lease.NativePages.Select((page, index) =>
                    page.Width == receipt.Pages[index].Width && page.Height == receipt.Pages[index].Height &&
                    page.DpiX is { } x && Math.Abs(x - 300) < 0.01 && page.DpiY is { } y && Math.Abs(y - 300) < 0.01).Any(valid => !valid))
                throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
            await RequireAsync(deadline.Token).ConfigureAwait(false);
            // Импорт уже владеет неизменяемой копией. Освобождаем дескриптор источника до точной очистки подготовленных данных.
            await input.DisposeAsync().ConfigureAwait(false); scope.Dispose(); scope = null;
            Trace("Ready", null); var result = new Artifact(lease, registration.Selection.Id, command.VersionFingerprint, receipt); lease = null; return result;
        }
        catch (Exception error) { Trace(stage, error); throw; }
        finally
        {
            try { if (lease is not null) await lease.DisposeAsync().ConfigureAwait(false); }
            finally { if (scope is not null) { try { scope.Dispose(); } catch (Exception error) { Trace("CleanupDebt", error); throw new DeliveryRefusalException(DeliveryIssue.CleanupFailed); } } }
        }
        async Task RequireAsync(CancellationToken ct)
        {
            var current = await reader.ReadAsync(facts.Origin, facts.Document.DocumentId, facts.Document.ActorId, ct).ConfigureAwait(false);
            if (current is null) throw new DeliveryRefusalException(DeliveryIssue.Denied);
            if (!facts.Matches(current, template)) throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
        }
        void Trace(string phase, Exception? error)
        {
            try { log.Log(error is null ? LogLevel.Information : LogLevel.Warning, "Electronic form {DocumentId}/{FormId} render {OperationId}: {Phase}; {ExceptionType}",
                command.DocumentId, command.FormId, command.ScopeId, phase, error?.GetType().Name); } catch { }
        }
    }
    private sealed class Artifact(IEditingArtifactLease lease, Guid registration, string fingerprint, ElectronicFormRenderReceipt receipt) : IElectronicFormPrintArtifact
    {
        public string VersionFingerprint => fingerprint;
        public Guid RegistrationId => registration;
        public IEditingArtifactLease Lease => lease;
        public ElectronicFormRenderReceipt? RenderReceipt => receipt;
        public ValueTask DisposeAsync() => lease.DisposeAsync();
    }
}
