using System.Buffers.Binary;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Private named-pipe command, read only in an owned isolated STA helper; paths are private staging, never source paths.</summary>
public sealed record NativePrintCommand(string Operation, string Printer = "", Guid Intent = default, int Actor = 0,
    PrintOrientation Orientation = PrintOrientation.Portrait, short Copies = 1, PrintScale Scale = PrintScale.Fit,
    PrintMargins? Margins = null, PrintSurface? Surface = null, string? Directory = null, int Pages = 0, int JobId = 0,
    PrintSurface? LandscapeSurface = null, ScannerCapture? Scanner = null, string? UdcJobName = null,
    ElectronicFormReportCommand? ElectronicForm = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(NativePrintCommand);
}

/// <summary>Safe typed worker result; no raw driver exception or document content is returned.</summary>
public sealed record NativePrintResponse(DeliveryIssue Issue, string[]? Printers = null, PrintSurface? Surface = null,
    int JobId = 0, bool Observed = false, bool CancelRequested = false, UdcProfileSnapshot? UdcProfile = null,
    NativePrintFailureStage FailureStage = NativePrintFailureStage.None, int FailureHResult = 0,
    ScannerDevice[]? Scanners = null, ScannerItem[]? ScannerItems = null, ScannerTransferFile[]? ScannedFiles = null,
    bool JobCompleted = false, ElectronicFormRenderReceipt? ElectronicForm = null);

/// <summary>Bounded worker diagnostic stages; no driver text, paths or document data.</summary>
public enum NativePrintFailureStage
{
    /// <summary>No worker failure was reported.</summary>
    None,
    /// <summary>Command validation or printer access failed.</summary>
    Dispatch,
    /// <summary>Opening the private XPS package failed.</summary>
    RenderOpen,
    /// <summary>Page serialization failed.</summary>
    RenderWrite,
    /// <summary>The writer did not request exactly one ticket per captured page.</summary>
    RenderTicketCount,
    /// <summary>Captured eform command/scope admission failed before any printer access.</summary>
    ElectronicFormAdmission,
    /// <summary>Original Report2005 load/session failed.</summary>
    ReportLoad,
    /// <summary>Original id/DT parameter setup failed.</summary>
    ReportParameters,
    /// <summary>Original per-page IMAGE/EMF render failed.</summary>
    ReportPage,
    /// <summary>Original per-page execution/page-settings read failed.</summary>
    ReportInfo,
    /// <summary>Bounded native EMF decoding failed.</summary>
    ElectronicFormRaster,
    /// <summary>Owned TIFF output/receipt failed.</summary>
    ElectronicFormOutput
}

/// <summary>Length-prefixed bounded JSON framing shared with the isolated helper; no stdout protocol or content logs.</summary>
public static class NativePrintProtocol
{
    private const int Limit = 1024 * 1024;
    /// <summary>Writes one bounded packet; caller owns the stream and deadline.</summary>
    public static async Task WriteAsync<T>(Stream stream, T value, CancellationToken token)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(value);
        if (body.Length > Limit) throw new InvalidDataException("Print packet exceeds limit.");
        byte[] header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, body.Length);
        await stream.WriteAsync(header, token).ConfigureAwait(false);
        await stream.WriteAsync(body, token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }
    /// <summary>Reads exactly one packet without allocating an unbounded line or trusting a peer length.</summary>
    public static async Task<T> ReadAsync<T>(Stream stream, CancellationToken token)
    {
        byte[] header = new byte[4]; await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is <= 0 or > Limit) throw new InvalidDataException("Invalid print packet.");
        byte[] body = new byte[length]; await stream.ReadExactlyAsync(body, token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(body) ?? throw new InvalidDataException("Invalid print packet.");
    }
}
