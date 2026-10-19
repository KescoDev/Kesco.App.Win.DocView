using System.Collections.Immutable;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Полные ограниченные метаданные выбранной страницы после Ready и фактического нулевого выхода рабочего процесса.</summary>
internal sealed record InspectedEditingAnnotations(ImmutableArray<NativeAnnotationMark> Marks, bool HasOpaqueContent);
/// <summary>Безопасная ошибка проверки формата; исходные имена файлов, теги, текст и сообщения исключений кодека не выходят из процесса.</summary>
internal sealed class AnnotationInspectionFailureException(string code) : Exception("Annotation inspection failed.")
{
    internal string Code { get; } = code;
}

/// <summary>Ограниченная межпроцессная передача слоёв выбранной страницы с общим наблюдаемым владением процессом и заданием поставщика артефактов.</summary>
internal sealed partial class EditingWorkerTransport
{
    /// <summary>Принимает метаданные только после полной ограниченной структуры и фактического нулевого выхода процесса.</summary>
    internal Task<InspectedEditingAnnotations> InspectAnnotationsAsync(AnnotationInspectionRequest request, CancellationToken token)
    {
        AnnotationInspectionProtocol.Validate(request);
        return RunAsync("--annotations-once-stdio", request, ReadAnnotationsAsync, TimeSpan.FromSeconds(30), token);
    }
    /// <summary>Отклоняет частичные, переставленные, повторные и чрезмерные метаданные до состояния слоя приложения.</summary>
    private static async Task<InspectedEditingAnnotations> ReadAnnotationsAsync(Stream input, CancellationToken token)
    {
        var first = await ReadAsync<AnnotationInspectionReply>(input, AnnotationInspectionProtocol.MaximumReplyBytes, token).ConfigureAwait(false);
        ThrowInspectionError(first);
        if (first.Version != 1 || first.Kind != "Start" || first.Position != 0 || first.Count is < 0 or > AnnotationInspectionProtocol.MaximumMarks ||
            first.Mark is not null || first.Error is not null) throw new InvalidDataException("Invalid annotation start.");
        var marks = ImmutableArray.CreateBuilder<NativeAnnotationMark>(first.Count); var ordinals = new HashSet<int>(); long characters = 0;
        for (int index = 0; index < first.Count; index++)
        {
            var reply = await ReadAsync<AnnotationInspectionReply>(input, AnnotationInspectionProtocol.MaximumReplyBytes, token).ConfigureAwait(false);
            ThrowInspectionError(reply);
            if (reply.Version != 1 || reply.Kind != "Mark" || reply.Count != first.Count || reply.Position != index || reply.Mark is null ||
                reply.HasOpaqueContent || reply.Error is not null) throw new InvalidDataException("Invalid annotation record order.");
            AnnotationInspectionProtocol.Validate(reply.Mark);
            if (!ordinals.Add(reply.Mark.Ordinal)) throw new InvalidDataException("Duplicate annotation source ordinal.");
            characters += AnnotationInspectionProtocol.Characters(reply.Mark);
            if (characters > AnnotationInspectionProtocol.MaximumCharacters) throw new InvalidDataException("Annotation metadata exceeds budget.");
            marks.Add(reply.Mark);
        }
        var ready = await ReadAsync<AnnotationInspectionReply>(input, AnnotationInspectionProtocol.MaximumReplyBytes, token).ConfigureAwait(false);
        ThrowInspectionError(ready);
        if (ready.Version != 1 || ready.Kind != "Ready" || ready.Count != first.Count || ready.Position != first.Count ||
            ready.Mark is not null || ready.HasOpaqueContent || ready.Error is not null) throw new InvalidDataException("Incomplete annotation inspection.");
        byte[] end = new byte[1];
        if (await input.ReadAsync(end, token).ConfigureAwait(false) != 0) throw new InvalidDataException("Unexpected annotation trailer.");
        return new(marks.ToImmutable(), first.HasOpaqueContent);
    }
    /// <summary>Ошибки не могут скрыто передать частичное содержимое как успешные метаданные и распространить системный диагностический текст.</summary>
    private static void ThrowInspectionError(AnnotationInspectionReply reply)
    {
        if (reply.Kind != "Error") return;
        if (reply.Version != 1 || reply.Count != 0 || reply.Position != 0 || reply.Mark is not null || reply.HasOpaqueContent ||
            reply.Error is not ("MissingFile" or "AccessDenied" or "IntegrityViolation" or "UnsupportedContent" or "InspectionFailed"))
            throw new InvalidDataException("Malformed annotation inspection error.");
        throw new AnnotationInspectionFailureException(reply.Error);
    }
}
