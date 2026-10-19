using DocView.Domain;

namespace DocView.Application;

/// <summary>Исходные зарегистрированные сведения задания UDC, сохраняемые сборкой зависимостей при обратном вызове и перезапуске.</summary>
/// <remarks>Identity comes from the actual submitted job, never the active document when a callback arrives.</remarks>
public sealed record UdcPendingJob(Guid IntentId, int ActorId, string Printer, int JobId,
    int DocumentId, int ImageId, int PrintedFormId, string FileName, DateTime SubmittedUtc)
{
    /// <summary>Создаёт уникальное имя исходного задания печати по прежним правилам. Сборка зависимостей использует его без расширения как фактическое название задания и сохраняет реальный идентификатор до Return.</summary>
    public static string CreateFileName(Guid intent, int documentId, int printedFormId)
    {
        if (intent == Guid.Empty || documentId <= 0 || printedFormId < 0) throw new ArgumentException("Invalid UDC capture.");
        string nonce = new System.Numerics.BigInteger(intent.ToByteArray(), isUnsigned: true).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return "#" + documentId.ToString(System.Globalization.CultureInfo.InvariantCulture) + "(" + nonce + ")"
            + (printedFormId == 0 ? "" : "#" + printedFormId.ToString(System.Globalization.CultureInfo.InvariantCulture)) + ".tif";
    }

    /// <summary>Проверяет точные прежние имя файла, документ и форму и исходное подтверждение реального задания.</summary>
    public bool IsValid()
    {
        var identity = UdcFileIdentity.Parse(FileName);
        return IntentId != Guid.Empty && ActorId > 0 && Printer is { Length: > 0 and <= 512 } && JobId > 0
            && DocumentId > 0 && ImageId >= 0 && PrintedFormId >= 0 && SubmittedUtc.Kind == DateTimeKind.Utc
            && identity?.DocumentId == DocumentId && identity.TypeId == PrintedFormId
            && FileName == CreateFileName(IntentId, DocumentId, PrintedFormId);
    }

    /// <summary>Извлекает ограниченное одноразовое значение, только если полное имя файла однозначно соответствует точным исходным данным.</summary>
    /// <remarks>This identifies a journal lookup; it grants no file, print or save authority.</remarks>
    public static bool TryReadIntent(string fileName, out Guid intent)
    {
        intent = Guid.Empty;
        var identity = UdcFileIdentity.Parse(fileName);
        if (identity is null) return false;
        int start = fileName.IndexOf('('), end = fileName.IndexOf(')');
        if (start < 0 || end <= start + 1 || end - start - 1 > 39) return false;
        if (!System.Numerics.BigInteger.TryParse(fileName.AsSpan(start + 1, end - start - 1),
            System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) || number.Sign <= 0) return false;
        byte[] bytes = number.ToByteArray(isUnsigned: true);
        if (bytes.Length > 16) return false;
        Span<byte> padded = stackalloc byte[16]; padded.Clear(); bytes.CopyTo(padded);
        var candidate = new Guid(padded);
        if (fileName != CreateFileName(candidate, identity.DocumentId, identity.TypeId)) return false;
        intent = candidate; return true;
    }
    /// <inheritdoc />
    public override string ToString() => nameof(UdcPendingJob);
}
