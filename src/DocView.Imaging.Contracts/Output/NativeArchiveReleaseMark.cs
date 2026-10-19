using System.Globalization;

namespace DocView.Imaging.Contracts;

/// <summary>Original archive audit mark metadata; positive identities are caller facts, never release authority.</summary>
/// <remarks>Worker-private only. Employee is used in file metadata, never assigned to server-owned audit columns.
/// The enclosing producer must retain an actual audit receipt before preparing or publishing this mark.</remarks>
public sealed record NativeArchiveReleaseMark(int LogId, int ImageId, int EmployeeId, string Transport = "D")
{
    /// <summary>Exact source BuildMark representation; X4 is a minimum width and does not truncate identities.</summary>
    public string Value
    {
        get { Validate(); return string.Create(CultureInfo.InvariantCulture, $"00714D50-{LogId:X4}#{Transport}-{ImageId:X4}-{EmployeeId:X4}"); }
    }

    /// <summary>Rejects fabricated zero identities and unsupported transport codes before file modification.</summary>
    public void Validate()
    {
        if (LogId <= 0 || ImageId <= 0 || EmployeeId <= 0 || Transport is not ("D" or "E"))
            throw new ArgumentException("Invalid archive mark metadata.");
    }

    /// <summary>Suppresses document/audit/employee identifiers from incidental diagnostics.</summary>
    public override string ToString() => nameof(NativeArchiveReleaseMark);
}
