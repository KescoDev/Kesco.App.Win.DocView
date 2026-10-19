using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Закрытая файловая команда метаданных через существующие собственные задание и стандартные потоки без декодирования изображений.</summary>
internal sealed partial class EditingWorkerTransport
{
    /// <summary>Принимает только полный ограниченный ответ и фактический нулевой выход процесса; файловый ввод-вывод не повторяет.</summary>
    /// <remarks>Root/record remain private stdin. Ten seconds plus finite teardown covers even blocked native flush.
    /// Error/cancellation after a write requires exact read/CAS; this method never infers whether rename happened.</remarks>
    internal Task<PrivateJournalReply> JournalAsync(PrivateJournalRequest request, CancellationToken token)
    {
        PrivateJournalProtocol.Validate(request);
        return RunAsync("--private-journal-v1-stdio",
            (input, ct) => WriteRequestAsync(input, request, PrivateJournalProtocol.MaximumRequestBytes, ct),
            async (output, ct) =>
            {
                var reply = await ReadAsync<PrivateJournalReply>(output, PrivateJournalProtocol.MaximumReplyBytes, ct).ConfigureAwait(false);
                if (reply.Version != 1 || reply.OperationId != request.OperationId ||
                    reply.Error is not (null or "Conflict" or "Capacity" or "AccessDenied" or "InvalidRecord" or "JournalIOFailed"))
                    throw new InvalidDataException("Malformed private journal reply.");
                if (reply.Error is not null) throw new PrivateJournalException(reply.Error);
                bool valid = request.Action switch
                {
                    "Write" => reply.Written && reply.Record is null && reply.Records is null,
                    "Read" => !reply.Written && reply.Records is null,
                    "Pending" => !reply.Written && reply.Record is null && reply.Records is not null && reply.Records.Length <= request.Maximum,
                    _ => false
                };
                if (!valid)
                    throw new InvalidDataException("Inconsistent private journal reply.");
                return reply;
            }, TimeSpan.FromSeconds(10), token);
    }
}

/// <summary>Безопасная закрытая причина рабочего процесса без путей хранения, содержимого и текста системных исключений.</summary>
internal sealed class PrivateJournalException(string code) : IOException("Private recovery journal operation failed.")
{
    /// <summary>Замкнутая причина протокола для обработки конфликта условной записи, ёмкости и ввода-вывода, а не текст поставщика.</summary>
    internal string Code { get; } = code;
}
