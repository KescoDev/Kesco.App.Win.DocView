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
            && identity?.DocumentId == DocumentId && identity.TypeId == PrintedFormId;
    }
    /// <inheritdoc />
    public override string ToString() => nameof(UdcPendingJob);
}
