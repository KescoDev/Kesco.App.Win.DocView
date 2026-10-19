using System.Runtime.CompilerServices;
using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Ограниченные искусственные страницы сканера, ошибка и отключение; не вызывает TWAIN/WIA и прежний пустой обработчик.</summary>
public sealed class SimulatedScannerSource : IScannerSource
{
    /// <summary>Вставляет однозначную ошибку устройства перед указанной страницей с нумерацией от единицы; null означает нормальное завершение.</summary>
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
