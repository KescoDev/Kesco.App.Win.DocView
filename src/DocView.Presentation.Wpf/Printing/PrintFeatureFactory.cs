using System.Windows;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Граница меню Print/PrintDoc; фабрика не выполняет драйверный, файловый и предметный ввод-вывод.</summary>
public static class PrintFeatureFactory
{
    /// <summary>Создаёт зафиксированное представление настроек и просмотра и одного исключительного ограниченного владельца доставки без скрытого запасного адаптера.</summary>
    public static PrintWindow Create(Window owner, PrintRequest request, IDeliveryAttemptStore journal,
        IPrintPreparation preparation, IPrintAdapter adapter,
        Func<DeliveryReceipt, CancellationToken, Task<DocumentSaveResult>>? returnToDocument = null,
        Func<ValueTask>? releaseAdapter = null)
    {
        var delivery = new DeliveryCoordinator(journal);
        return new(new PrintViewModel(new(delivery, preparation, adapter), request, returnToDocument, adapter as IPrinterCatalog), ReleaseAsync) { Owner = owner };
        async ValueTask ReleaseAsync()
        { await delivery.DisposeAsync(); if (releaseAdapter is not null) await releaseAdapter(); }
    }
}
