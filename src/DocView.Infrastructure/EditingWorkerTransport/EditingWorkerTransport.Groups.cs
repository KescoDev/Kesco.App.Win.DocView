using System.Collections.Immutable;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Полные каталоги только метаданных через тот же собственный процесс и транспорт задания, что проверка страниц.</summary>
internal sealed partial class EditingWorkerTransport
{
    /// <summary>Владеет одним ограниченным чтением артефакта и отклоняет неполные, повторные, неупорядоченные и чрезмерные подписи.</summary>
    internal Task<ImmutableHashSet<string>> InspectGroupsAsync(AnnotationGroupRequest request, CancellationToken token)
    {
        AnnotationGroupProtocol.Validate(request);
        return RunAsync("--annotation-groups-once-stdio", (input, ct) =>
            WriteRequestAsync(input, request, AnnotationGroupProtocol.MaximumRequestBytes, ct), ReadGroupsAsync, TimeSpan.FromMinutes(2), token);
    }
    private static async Task<ImmutableHashSet<string>> ReadGroupsAsync(Stream input, CancellationToken token)
    {
        var start = await ReadAsync<AnnotationGroupReply>(input, AnnotationGroupProtocol.MaximumReplyBytes, token).ConfigureAwait(false);
        CheckGroupError(start);
        if (start.Version != 1 || start.Kind != "Start" || start.Position != 0 || start.Count is < 0 or > AnnotationGroupProtocol.MaximumGroups ||
            start.Group is not null || start.Error is not null) throw new InvalidDataException("Invalid annotation group start.");
        var groups = ImmutableHashSet.CreateBuilder<string>(StringComparer.Ordinal); long characters = 0; string? previous = null;
        for (int index = 0; index < start.Count; index++)
        {
            var reply = await ReadAsync<AnnotationGroupReply>(input, AnnotationGroupProtocol.MaximumReplyBytes, token).ConfigureAwait(false);
            CheckGroupError(reply);
            if (reply.Version != 1 || reply.Kind != "Group" || reply.Count != start.Count || reply.Position != index || reply.Group is null || reply.Error is not null)
                throw new InvalidDataException("Invalid annotation group record.");
            AnnotationGroupProtocol.ValidateGroup(reply.Group);
            if (previous is not null && StringComparer.Ordinal.Compare(previous, reply.Group) >= 0 || !groups.Add(reply.Group))
                throw new InvalidDataException("Invalid annotation group ordering.");
            previous = reply.Group; characters += reply.Group.Length;
            if (characters > AnnotationGroupProtocol.MaximumCharacters) throw new InvalidDataException("Annotation groups exceed budget.");
        }
        var ready = await ReadAsync<AnnotationGroupReply>(input, AnnotationGroupProtocol.MaximumReplyBytes, token).ConfigureAwait(false);
        CheckGroupError(ready);
        if (ready.Version != 1 || ready.Kind != "Ready" || ready.Count != start.Count || ready.Position != start.Count || ready.Group is not null || ready.Error is not null)
            throw new InvalidDataException("Incomplete annotation groups.");
        return groups.ToImmutable(); // RunAsync независимо требует EOF и фактический нулевой код выхода процесса.
    }
    private static void CheckGroupError(AnnotationGroupReply reply)
    {
        if (reply.Kind != "Error") return;
        if (reply.Version != 1 || reply.Count != 0 || reply.Position != 0 || reply.Group is not null ||
            reply.Error is not ("MissingFile" or "AccessDenied" or "IntegrityViolation" or "UnsupportedContent" or "InspectionFailed"))
            throw new InvalidDataException("Invalid annotation group error.");
        throw new AnnotationInspectionFailureException(reply.Error);
    }
}
