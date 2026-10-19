using DocView.Domain;

namespace DocView.Application;

/// <summary>Справочник выбора типов, отделённый от папок архива, чьи фильтры организации, даты и документов исключили бы допустимые варианты.</summary>
/// <remarks>Used by B09 SelectTypeDialog replacement. All methods are read-only and preserve caller cancellation;
/// providers localize names and page in deterministic caption/ID order. No settings initialization or synonym snapshot writes.</remarks>
public interface ITypeLookupReader
{
    /// <summary>Читает страницу именованных типов, прямых потомков или синонимов безымянного родителя; для связанных разделов требуется родитель.</summary>
    Task<LookupPage> ReadTypeLookupAsync(DocumentTypeLookupSection section,int? parentId,string text,PageRequest page,CancellationToken token);
    /// <summary>Проверяет наличие любого непосредственного потомка, включая скрытые в списках безымянные группы; управляет исходным значением флажка C.</summary>
    Task<bool> HasTypeChildrenAsync(int typeId,CancellationToken token);
    /// <summary>Находит страницу основного списка для именованного типа при переходе двойным щелчком по связанному элементу; null означает недоступность выбора.</summary>
    Task<int?> LocateTypeLookupAsync(int typeId,CancellationToken token);
    /// <summary>Разрешает не более 100 исходных выбранных идентификаторов, включая безымянные группы; отсутствующие не заменяет.</summary>
    Task<IReadOnlyList<LookupEntry>> ReadTypeNamesAsync(IReadOnlyList<int> ids,CancellationToken token);
}
