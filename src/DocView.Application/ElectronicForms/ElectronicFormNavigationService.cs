using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Повторно проверяет полномочия электронных данных перед определением независимого от движка адреса формы; не открывает браузер и не сохраняет форму.</summary>
/// <remarks>Document View calls and awaits this service after selecting ElectronicData. Reader and pure URI policy
/// are borrowed; database/filesystem/browser objects never enter Application. SQL uses the central command timeout
/// and caller cancellation, with safe user errors and structured timing. Production form-save belongs to B11/B13.</remarks>
public sealed class ElectronicFormNavigationService(IElectronicFormReader reader,IElectronicFormNavigationPolicy policy,ILogger logger,
    IWebFormAddressReader? databaseAddresses = null)
{
    /// <summary>Возвращает настроенный разрешённый URL, только пока электронные данные существуют в зафиксированном разрешённом контексте.</summary>
    public async Task<Uri> ResolveAsync(DocumentReadContext context,int documentId,Guid subscriptionId,bool mainWindow,
        bool showWebPanel,Uri? fallback,IReadOnlySet<string> origins,CancellationToken token)
    {
        if(documentId<=0)throw new ArgumentOutOfRangeException(nameof(documentId));
        var operation=Guid.NewGuid();var watch=Stopwatch.StartNew();string outcome="failed";
        using var scope=logger.BeginScope(new Dictionary<string,object>{{"OperationId",operation},{"Operation","ElectronicFormNavigation"},{"DocumentId",documentId}});
        logger.LogDebug("Electronic form navigation started");
        try
        {
            var metadata=await reader.ReadFormAsync(context,documentId,token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if(metadata is null||!metadata.HasElectronicData)throw new DocumentContentException("Электронная форма больше недоступна в выбранном контексте.");
            if(metadata.DocumentId!=documentId||metadata.TypeId<=0)throw new InvalidDataException("Invalid electronic form metadata.");
            if(string.IsNullOrEmpty(metadata.UrlTemplate) && databaseAddresses is not null)
                fallback = await databaseAddresses.ReadAsync(WebFormAddressKind.ElectronicForm, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            logger.LogDebug("Electronic form address source: {AddressSource}, template present {TemplatePresent}",
                string.IsNullOrEmpty(metadata.UrlTemplate)?"ConfiguredFallback":"AuthorizedDocumentType", !string.IsNullOrEmpty(metadata.UrlTemplate));
            var uri=policy.Resolve(new(metadata,subscriptionId,mainWindow,showWebPanel,fallback,origins)
                { AuthorizeDocumentTypeOrigin = true });
            outcome="resolved";return uri;
        }
        catch(OperationCanceledException)when(!token.IsCancellationRequested)
        {outcome="timeout";throw new DocumentContentException("Время получения электронной формы истекло.");}
        catch(DocumentContentException){throw;}
        catch(OperationCanceledException){outcome="cancelled";throw;}
        catch(Exception error){logger.LogWarning("Electronic form resolution failed: {ExceptionType}",error.GetType().Name);
            throw new DocumentContentException("Не удалось получить адрес электронной формы.");}
        finally{logger.LogInformation("Electronic form navigation ended: {Outcome}, elapsed {ElapsedMs} ms",outcome,watch.ElapsedMilliseconds);}
    }
}
