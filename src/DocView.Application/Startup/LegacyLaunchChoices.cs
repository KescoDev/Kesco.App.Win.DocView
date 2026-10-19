namespace DocView.Application;

/// <summary>Только видимый кандидат; его идентификатор не даёт права сохранять и объединять.</summary>
public sealed record LegacyLaunchCandidate(int DocumentId,string Name,string TypeName,string Number,DateOnly? Date,bool HasElectronicForm=false);
/// <summary>Страница из 100 строк с одной дополнительной строкой поставщика; без скрытых строк и общего количества.</summary>
public sealed record LegacyLaunchChoicePage(IReadOnlyList<LegacyLaunchCandidate> Items,bool HasMore);
