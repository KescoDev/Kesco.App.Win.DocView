namespace DocView.Application;

/// <summary>Исходная привязка источника master.dbo.sp_SendFax, предоставленная владельцем реального источника факса.</summary>
/// <remarks>The server-visible file identity and archive/image IDs come from the prepared source, never from an
/// arbitrary UI path. The owner retains source readiness/rights through dispatch and preserves it on Unknown.</remarks>
public interface IPreparedLegacyFax : IPreparedFax
{
    /// <summary>Исходный параметр КодАрхиваИзображений, а не угаданный номер SQL-сервера.</summary>
    int ImageArchiveId { get; }
    /// <summary>Существующий контракт доступного серверу FileName; без клиентского повторного открытия и копирования в выдуманный общий ресурс.</summary>
    string ServerFileName { get; }
    /// <summary>Необязательный исходный аргумент Code; ноль означает пропуск аргумента, как в FaxDALC.SendFax.</summary>
    int DocumentImageId { get; }
}
