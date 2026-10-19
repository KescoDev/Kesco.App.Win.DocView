using DocView.Domain;

namespace DocView.Application;

/// <summary>Original registered UDC job capture, retained by composition across callback/restart.</summary>
/// <remarks>Identity comes from the actual submitted job, never the active document when a callback arrives.</remarks>
public sealed record UdcPendingJob(Guid IntentId, int ActorId, string Printer, int JobId,
    int DocumentId, int ImageId, int PrintedFormId, string FileName, DateTime SubmittedUtc)
{
    /// <summary>Creates a unique legacy-compatible basename for the original print job. Composition must use
    /// its extensionless value as the actual spooler title and persist the returned real job ID before Return.</summary>
    public static string CreateFileName(Guid intent, int documentId, int printedFormId)
    {
        if (intent == Guid.Empty || documentId <= 0 || printedFormId < 0) throw new ArgumentException("Invalid UDC capture.");
        string nonce = new System.Numerics.BigInteger(intent.ToByteArray(), isUnsigned: true).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return "#" + documentId.ToString(System.Globalization.CultureInfo.InvariantCulture) + "(" + nonce + ")"
            + (printedFormId == 0 ? "" : "#" + printedFormId.ToString(System.Globalization.CultureInfo.InvariantCulture)) + ".tif";
    }

    /// <summary>Checks exact legacy filename/document/form identity and original native job evidence.</summary>
    public bool IsValid()
    {
        var identity = UdcFileIdentity.Parse(FileName);
        return IntentId != Guid.Empty && ActorId > 0 && Printer is { Length: > 0 and <= 512 } && JobId > 0
            && DocumentId > 0 && ImageId >= 0 && PrintedFormId >= 0 && SubmittedUtc.Kind == DateTimeKind.Utc
            && identity?.DocumentId == DocumentId && identity.TypeId == PrintedFormId
            && FileName == CreateFileName(IntentId, DocumentId, PrintedFormId);
    }

    /// <summary>Extracts the bounded nonce only when the complete basename round-trips to the exact original capture.</summary>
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
