using DocView.Domain;

namespace DocView.Application;

/// <summary>Разрешённые сведения о наличии электронных данных и шаблон навигации типа; не содержимое формы.</summary>
public sealed record ElectronicFormMetadata(int DocumentId,int TypeId,bool HasElectronicData,bool HasImages,string UrlTemplate);

/// <summary>Чтение метаданных электронной формы для точного источника независимо от элементов браузера и веб-передачи.</summary>
public interface IElectronicFormReader
{
    /// <summary>Возвращает null после отзыва доступа к источнику или документу; пустой шаблон означает проблему настройки возможности, а не пустое изображение.</summary>
    Task<ElectronicFormMetadata?> ReadFormAsync(DocumentReadContext context,int documentId,CancellationToken token);
}

/// <summary>Типизированное намерение навигации браузера из доверенных метаданных документа и состояния представления под управлением владельца.</summary>
/// <remarks>No form saving or document signing is authorized by this request. Ports perform their independent business checks.</remarks>
public sealed record ElectronicFormNavigation(ElectronicFormMetadata Metadata,Guid Subscription,bool IsMainWindow,
    bool ShowWebPanel,Uri? SettingsFallback,IReadOnlySet<string> AllowedOrigins)
{
    /// <summary>Только разрешённый читатель документа предоставляет доступ к точному источнику шаблона из БД; запасные источники не разрешаются.</summary>
    public bool AuthorizeDocumentTypeOrigin { get; init; }
}

/// <summary>Чистый адаптер навигации, заменяющий прежнюю замену строки запроса; не выполняет сетевую работу и действия интерфейса.</summary>
public interface IElectronicFormNavigationPolicy
{
    /// <summary>Создаёт разрешённый HTTP(S) URL формы либо отклоняет недоступную или небезопасную конфигурацию до запуска браузера.</summary>
    Uri Resolve(ElectronicFormNavigation navigation);
}
