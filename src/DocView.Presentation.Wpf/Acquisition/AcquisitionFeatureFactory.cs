using System.Windows;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Граница SystemFolder/Scaner, принимающая фактически зарегистрированный источник и зафиксированные полномочия цели сохранения.</summary>
public static class AcquisitionFeatureFactory
{
    /// <summary>Создаёт явный выбор устройства; просмотр ожидает входящее окно сохранения и все заимствования источников. Набор сканирования удерживается до завершения просмотра, необязательная очистка адаптера следует после завершения модели.</summary>
    public static ScannerWindow CreateScanner(Window owner, IScannerDeviceAdapter scanner,
        Func<IScannerCaptureBatch, CancellationToken, Task> review, Func<ValueTask>? release = null) =>
        new(new ScannerViewModel(scanner, review), release) { Owner = owner };

    /// <summary>Передаёт источник, наблюдателя и одного владельца доставки ограниченному представлению; исходные файлы здесь не удаляются.</summary>
    public static IncomingFilesWindow Create(Window owner, IIncomingFileSource source, int actorId,
        AcquisitionMode mode, AcquisitionTarget? target, IAcquisitionSaveConsumer save,
        IDeliveryAttemptStore journal, IIncomingPreviewRenderer? renderer = null, IExternalListProfileStore? profiles = null,
        LegacyWorkspaceContext context = LegacyWorkspaceContext.SystemFolder)
    {
        var delivery = new DeliveryCoordinator(journal);
        return new(new AcquisitionViewModel(source, new(source, save, delivery), actorId, mode, target, renderer), delivery.DisposeAsync, profiles, context) { Owner = owner };
    }
}
