using System.Runtime.CompilerServices;
using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Finite synthetic scanner pages/error/disconnect; never invokes a TWAIN/WIA or legacy-empty handler.</summary>
public sealed class SimulatedScannerSource : IScannerSource
{
    /// <summary>Injects a deterministic device failure before this one-based page; null means normal completion.</summary>
    public int? FailAtPage { get; set; }
    /// <inheritdoc />
    public async IAsyncEnumerable<ScannerPage> ScanAsync(int maximumPages, [EnumeratorCancellation] CancellationToken token)
    {
        if (maximumPages is <= 0 or > 100) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        for (int number = 1; number <= maximumPages; number++)
        {
            token.ThrowIfCancellationRequested();
            if (FailAtPage == number) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            await Task.Delay(1, token).ConfigureAwait(false);
            yield return new(number, new MemoryStream(new byte[] { (byte)number }, writable: false));
        }
    }
}
