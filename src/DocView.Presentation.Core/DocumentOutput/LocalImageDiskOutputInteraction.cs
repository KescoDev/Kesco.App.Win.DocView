using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Одно явно выбранное локальное изображение, владеющее неиспользованной непрозрачной регистрацией до завершения импорта.</summary>
public sealed record LocalImageDiskOutputImport(IEditingImportRegistration Registration, string DisplayName);

/// <summary>Взаимодействие платформы и владелец ресурсов, заимствуемый независимой моделью вывода.</summary>
/// <remarks>Paths remain UI input to the technical destination registry, never publication authority.
/// Disposal drains the use case before releasing destination registrations and native providers;
/// a failed disposal retains the same owner for a later explicit close.</remarks>
public interface ILocalImageDiskOutputInteraction : IAsyncDisposable
{
    /// <summary>Возвращает отменяемый явный выбор без публикации вывода.</summary>
    Task<LocalImageDiskOutputImport?> PickSourceAsync(CancellationToken token);
    /// <summary>Проверяет и регистрирует явно подтверждённое несинхронизированное локальное назначение.</summary>
    Task<DiskOutputDestination?> PickDestinationAsync(string path, bool confirmedUnsyncedLocal, CancellationToken token);
}
