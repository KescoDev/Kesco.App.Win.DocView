using System.Runtime.CompilerServices;
using System.Diagnostics;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Отдельно наблюдаемые шаги после уже зафиксированной подписи; ни один не представляет саму транзакцию подписи.</summary>
public enum SignatureFollowupStep
{
    /// <summary>Настроенный текст сообщения, определённый до аннулирования рабочего источника необязательным удалением.</summary>
    MessageTemplate,
    /// <summary>Отметка прочтения одного разрешённого текущего или замещаемого сотрудника, уже зафиксированная к моменту выдачи.</summary>
    ReadMessages,
    /// <summary>Одно подтверждённое полное рабочее действие для зафиксированного сотрудника рабочей области.</summary>
    EndWork,
    /// <summary>Вызывающая сторона может открыть явный редактор получателей; само событие не отправляет сообщение.</summary>
    MessageReady
}

/// <summary>Один результат или квитанция продолжения; потребитель синхронно регистрирует историю до запроса следующего события.</summary>
/// <remarks>MessageText is UI input only, never diagnostic data. Failed steps do not undo or repeat the signature.
/// A failed end-work write can be uncertain; owner re-reads its workspace rather than replaying automatically.</remarks>
public sealed record SignatureFollowupEvent(SignatureFollowupStep Step, bool Failed = false,
    MessageReadReceipt? ReadReceipt = null, WorkBatchReceipt? WorkReceipt = null, string? MessageText = null, bool Uncertain = false);

/// <summary>Наблюдаемая подготовка прочтения, работы и сообщений после фиксации с сохранением выбранного удаления.</summary>
/// <remarks>Initiated after the ViewModel records the actual signature receipt/history. Async iteration gives the
/// caller each confirmed read/work receipt before any later cancellation, so portable presentation can register
/// history on its own context. Dependencies own finite deadlines; service has no UI context/timers/background task.
/// External message window remains a Presentation interaction and its cancel never reverses the signature.
/// The workspace employee is captured separately from employee-for; substitutions are rechecked by work/read ports.</remarks>
public sealed class SignaturePostCommitService(DocumentSignatureService signatures, MessageReadService read,
    WorkBatchService work, ILogger<SignaturePostCommitService> logger)
{
    /// <summary>Однократно выполняет разрешённые продолжения подтверждённого добавления; ошибки являются явными событиями, а не автоматическими повторами записи.</summary>
    public async IAsyncEnumerable<SignatureFollowupEvent> RunAsync(DocumentSignatureSnapshot original,
        DocumentSignatureIntent intent, DocumentSignatureReceipt committed, int workspaceEmployeeId,
        [EnumeratorCancellation] CancellationToken token)
    {
        if (committed.Outcome != DocumentSignatureOutcome.Committed || committed.Scope != original.Scope ||
            committed.Signature is not { } actual || actual.ActorId != original.Properties.ActorId ||
            actual.EmployeeForId != intent.EmployeeForId || actual.Kind != (byte)intent.Kind || committed.RemovedConfirmationTransactions != 0)
            throw new ArgumentException("Post-commit requires a confirmed matching added signature.", nameof(committed));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workspaceEmployeeId);
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["OperationId"] = Guid.NewGuid(),
            ["Operation"] = "Signature.PostCommit",
            ["DocumentId"] = original.Scope.DocumentId,
            ["SignatureId"] = actual.Id
        });
        logger.LogInformation("Signature follow-ups started after confirmed receipt");
        string? message = null; bool failed = false, completed = false; var watch = Stopwatch.StartNew();
        try
        {
            // Определяем в исходном контексте до явного завершения работы, намеренно удаляющего его принадлежность.
            if (intent.SendMessage)
            {
                var messageScope = original.Scope.Origin is CatalogDocumentContext or SearchResultsContext
                    ? original.Scope with { Origin = new DocumentNodeContext(original.Scope.DocumentId) } : original.Scope;
                try { message = await signatures.ReadMessageTextAsync(messageScope, intent.Kind, token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception error)
                {
                    logger.LogWarning(error, "Signature follow-up failed: {Step}", SignatureFollowupStep.MessageTemplate);
                    failed = true; message = intent.Kind switch
                    { DocumentSignatureKind.Final => "Работа завершена", DocumentSignatureKind.Annul => "Изображение аннулировано", _ => "Документ подписан" };
                }
                if (failed) yield return new(SignatureFollowupStep.MessageTemplate, Failed: true);
            }

            // Прежняя система отмечает сообщения прочитанными только в ветви отправки; одна подпись не должна незаметно читать их.
            if (intent.SendMessage)
            {
                bool readFailed = false;
                await using (var marks = read.MarkSelectionAsync([original.Scope.DocumentId], true, token).GetAsyncEnumerator(token))
                {
                    while (true)
                    {
                        MessageReadReceipt? receipt = null; bool more = false;
                        try { more = await marks.MoveNextAsync().ConfigureAwait(false); if (more) receipt = marks.Current; }
                        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                        catch (Exception error)
                        { logger.LogWarning(error, "Signature follow-up failed: {Step}", SignatureFollowupStep.ReadMessages); readFailed = true; }
                        if (receipt is not null) yield return new(SignatureFollowupStep.ReadMessages, ReadReceipt: receipt);
                        if (!more || readFailed) break;
                    }
                }
                if (readFailed) { failed = true; yield return new(SignatureFollowupStep.ReadMessages, Failed: true, Uncertain: true); }
            }

            if (intent.RemoveFromWork)
            {
                WorkBatchReceipt? receipt = null; bool workFailed = false, workUncertain = false;
                try
                {
                    receipt = await work.ApplyAsync(new(workspaceEmployeeId, [original.Scope.DocumentId], [], EndWork: true), token).ConfigureAwait(false);
                    workFailed = receipt is null;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception error)
                { logger.LogWarning(error, "Signature follow-up failed: {Step}", SignatureFollowupStep.EndWork); workFailed = true; workUncertain = true; }
                if (workFailed) { failed = true; yield return new(SignatureFollowupStep.EndWork, Failed: true, Uncertain: workUncertain); }
                else yield return new(SignatureFollowupStep.EndWork, WorkReceipt: receipt);
            }

            token.ThrowIfCancellationRequested();
            if (intent.SendMessage) yield return new(SignatureFollowupStep.MessageReady, MessageText: message);
            completed = true;
        }
        finally
        {
            logger.LogInformation("Signature follow-ups ended: {Outcome}; degraded {Degraded}; elapsed {ElapsedMs} ms",
                completed ? "Completed" : token.IsCancellationRequested ? "CancelledAfterCommit" : "StoppedAfterCommit", failed, watch.ElapsedMilliseconds);
        }
    }
}
