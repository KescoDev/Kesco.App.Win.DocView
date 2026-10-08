namespace DocView.Application;

/// <summary>Explicit scanner feed selection; Default retains the observed device configuration.</summary>
public enum ScannerFeedMode
{
    /// <summary>Do not change the device's selected source or ordering.</summary>
    Default,
    /// <summary>Acquire one flatbed image.</summary>
    Flatbed,
    /// <summary>Acquire feeder pages in device order.</summary>
    Feeder,
    /// <summary>Acquire feeder front/back pages in front-first order, only if supported.</summary>
    DuplexFrontFirst
}

/// <summary>Private device identity displayed only in the scanner chooser.</summary>
public sealed record ScannerDevice(string Id, string Name)
{
    /// <inheritdoc />
    public override string ToString() => nameof(ScannerDevice);
}

/// <summary>Explicit bounded scan capture. Null DPI preserves driver resolution; no legacy DPI is invented.</summary>
public sealed record ScannerCapture(string DeviceId, string ItemId, int MaximumPages,
    ScannerFeedMode Feed = ScannerFeedMode.Default, int? DpiX = null, int? DpiY = null)
{
    /// <summary>Rejects malformed or unbounded requests before device interaction.</summary>
    public bool IsValid() => DeviceId is { Length: > 0 and <= 1024 } && ItemId is { Length: > 0 and <= 1024 }
        && MaximumPages is > 0 and <= 100 && Enum.IsDefined(Feed)
        && (DpiX is null || DpiX is >= 50 and <= 2400) && (DpiY is null || DpiY is >= 50 and <= 2400)
        && (Feed != ScannerFeedMode.Flatbed || MaximumPages == 1)
        && (Feed != ScannerFeedMode.DuplexFrontFirst || MaximumPages % 2 == 0);
    /// <inheritdoc />
    public override string ToString() => nameof(ScannerCapture);
}

/// <summary>A transfer item's actual device identity and current device settings.</summary>
public sealed record ScannerItem(string Id, string Name, int? DpiX, int? DpiY, bool CanSelectFeed)
{
    /// <inheritdoc />
    public override string ToString() => nameof(ScannerItem);
}

/// <summary>Safe result metadata for one private TIFF transfer; pages preserve driver order.</summary>
public sealed record ScannerTransferFile(string Name, int FirstPage, int PageCount, long Bytes)
{
    /// <inheritdoc />
    public override string ToString() => nameof(ScannerTransferFile);
}

/// <summary>Explicit device boundary; acquisition is separate from device discovery and archive import.</summary>
public interface IScannerDeviceAdapter
{
    /// <summary>Enumerates scanners without starting a capture.</summary>
    ValueTask<IReadOnlyList<ScannerDevice>> ListAsync(CancellationToken token);
    /// <summary>Reads the selected device's transfer items and defaults.</summary>
    ValueTask<IReadOnlyList<ScannerItem>> ReadItemsAsync(string deviceId, CancellationToken token);
    /// <summary>Captures one complete ordered batch; cancellation/error never returns implicit partial success.</summary>
    ValueTask<IScannerCaptureBatch> CaptureAsync(ScannerCapture request, CancellationToken token);
}

/// <summary>Acquired output owner retained through explicit review/import; no automatic archive mutation.</summary>
public interface IScannerCaptureBatch : IAsyncDisposable
{
    /// <summary>Device transfer order, independent of the directory's display sorting.</summary>
    IReadOnlyList<ScannerTransferFile> Files { get; }
    /// <summary>Read holds borrowed by existing incoming/save workflows.</summary>
    IIncomingFileSource Source { get; }
}
