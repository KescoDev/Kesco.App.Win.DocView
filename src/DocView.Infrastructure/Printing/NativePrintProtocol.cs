using System.Buffers.Binary;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Закрытая команда именованного канала, читаемая только собственным изолированным помощником STA; пути относятся к закрытому промежуточному хранению, а не источникам.</summary>
public sealed record NativePrintCommand(string Operation, string Printer = "", Guid Intent = default, int Actor = 0,
    PrintOrientation Orientation = PrintOrientation.Portrait, short Copies = 1, PrintScale Scale = PrintScale.Fit,
    PrintMargins? Margins = null, PrintSurface? Surface = null, string? Directory = null, int Pages = 0, int JobId = 0,
    PrintSurface? LandscapeSurface = null, ScannerCapture? Scanner = null, string? UdcJobName = null,
    ElectronicFormReportCommand? ElectronicForm = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(NativePrintCommand);
}

/// <summary>Безопасный типизированный результат рабочего процесса без исходного исключения драйвера и содержимого документа.</summary>
public sealed record NativePrintResponse(DeliveryIssue Issue, string[]? Printers = null, PrintSurface? Surface = null,
    int JobId = 0, bool Observed = false, bool CancelRequested = false, UdcProfileSnapshot? UdcProfile = null,
    NativePrintFailureStage FailureStage = NativePrintFailureStage.None, int FailureHResult = 0,
    ScannerDevice[]? Scanners = null, ScannerItem[]? ScannerItems = null, ScannerTransferFile[]? ScannedFiles = null,
    bool JobCompleted = false, ElectronicFormRenderReceipt? ElectronicForm = null);

/// <summary>Ограниченные диагностические стадии рабочего процесса без текста драйвера, путей и данных документа.</summary>
public enum NativePrintFailureStage
{
    /// <summary>Ошибка рабочего процесса не сообщалась.</summary>
    None,
    /// <summary>Ошибка проверки команды или доступа к принтеру.</summary>
    Dispatch,
    /// <summary>Ошибка открытия закрытого пакета XPS.</summary>
    RenderOpen,
    /// <summary>Ошибка сериализации страницы.</summary>
    RenderWrite,
    /// <summary>Средство записи не запросило ровно один билет печати для каждой зафиксированной страницы.</summary>
    RenderTicketCount,
    /// <summary>Исходные команда электронной формы и область не прошли допуск до доступа к принтеру.</summary>
    ElectronicFormAdmission,
    /// <summary>Ошибка исходной загрузки или сеанса Report2005.</summary>
    ReportLoad,
    /// <summary>Ошибка исходной настройки параметров id/DT.</summary>
    ReportParameters,
    /// <summary>Ошибка исходной постраничной отрисовки IMAGE/EMF.</summary>
    ReportPage,
    /// <summary>Ошибка исходного постраничного выполнения или чтения параметров страницы.</summary>
    ReportInfo,
    /// <summary>Ошибка ограниченного декодирования EMF системными средствами.</summary>
    ElectronicFormRaster,
    /// <summary>Ошибка собственного вывода TIFF и квитанции.</summary>
    ElectronicFormOutput
}

/// <summary>Общая с изолированным помощником ограниченная структура JSON с префиксом длины; без протокола stdout и журналов содержимого.</summary>
public static class NativePrintProtocol
{
    private const int Limit = 1024 * 1024;
    /// <summary>Записывает ограниченный пакет; поток и срок принадлежат вызывающей стороне.</summary>
    public static async Task WriteAsync<T>(Stream stream, T value, CancellationToken token)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(value);
        if (body.Length > Limit) throw new InvalidDataException("Print packet exceeds limit.");
        byte[] header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, body.Length);
        await stream.WriteAsync(header, token).ConfigureAwait(false);
        await stream.WriteAsync(body, token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }
    /// <summary>Читает ровно один пакет без выделения неограниченной строки и доверия длине другой стороны.</summary>
    public static async Task<T> ReadAsync<T>(Stream stream, CancellationToken token)
    {
        byte[] header = new byte[4]; await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is <= 0 or > Limit) throw new InvalidDataException("Invalid print packet.");
        byte[] body = new byte[length]; await stream.ReadExactlyAsync(body, token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(body) ?? throw new InvalidDataException("Invalid print packet.");
    }
}
