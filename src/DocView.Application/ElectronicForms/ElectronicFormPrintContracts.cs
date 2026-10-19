using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Точные пять исходных полей строки fn_ПечатныеФормы без выдуманных версии, языка и идентификатора изображения.</summary>
public sealed record ElectronicFormPrintTemplate(int FormId, string Name, string Url, byte PrintType, short PaperSize)
{
    /// <summary>Проверяет ограниченные исходные данные; неподдерживаемый тип печати вызывает отказ возможности, а не угадывание средства отрисовки.</summary>
    public void Validate()
    {
        if (FormId <= 0 || Name is null || Name.Length > 100 || Url is not { Length: > 0 and <= 300 })
            throw new ArgumentException("Invalid original electronic-form print template.");
    }
    /// <inheritdoc />
    public override string ToString() => nameof(ElectronicFormPrintTemplate);
}

/// <summary>Фактическая видимая версия документа и электронных данных и возвращённые исходные шаблоны для зафиксированных исполнителя и источника.</summary>
public sealed record ElectronicFormPrintFacts(DocumentReadContext Origin, DocumentPropertySnapshot Document,
    DateTime DataModifiedAt, int DataModifiedBy, ImmutableArray<ElectronicFormPrintTemplate> Templates)
{
    /// <summary>Проверяет структуру реального источника. Принадлежность шаблона и полномочия чтения разрешают исходную печать электронной формы независимо от Email.</summary>
    public void Validate()
    {
        if (Origin is null or SimulatorDocumentContext || Document is null || Document.DocumentId <= 0 || Document.ActorId <= 0 ||
            !Document.HasElectronicData || DataModifiedAt.Year < 1753 || DataModifiedBy < 0 || Templates.IsDefault || Templates.Length > 64 ||
            Templates.Any(template => template is null) || Templates.Select(template => template.FormId).Distinct().Count() != Templates.Length)
            throw new ArgumentException("Invalid captured electronic-form print facts.");
        foreach (var template in Templates) template.Validate();
    }
    /// <summary>Сравнивает реальную версию документа и данных и только выбранную фактическую строку; порядок каталога не является серверной версией.</summary>
    public bool Matches(ElectronicFormPrintFacts current, ElectronicFormPrintTemplate selected) => current is not null &&
        Origin == current.Origin && Document.HasSameRevision(current.Document) && DataModifiedAt == current.DataModifiedAt &&
        DataModifiedBy == current.DataModifiedBy && current.Templates.SingleOrDefault(template => template.FormId == selected.FormId) == selected;
    /// <inheritdoc />
    public override string ToString() => nameof(ElectronicFormPrintFacts);
}

/// <summary>Исходное чтение от текущего пользователя без принтера, аудита, файловых действий и внешних веб-эффектов.</summary>
public interface IElectronicFormPrintFactsReader
{
    /// <summary>Null после исчезновения, отзыва доступа или отсутствия электронных данных; пустой каталог означает проблему настройки возможности.</summary>
    Task<ElectronicFormPrintFacts?> ReadAsync(DocumentReadContext origin, int documentId, int actorId, CancellationToken token);
}

/// <summary>Ограниченная исходная команда отрисовки Report2005, отделённая от SQL, источника чтения и финансовых данных документа.</summary>
/// <remarks>VersionFingerprint binds actual parent source metadata; it is not an invented database version column.</remarks>
public sealed record ElectronicFormReportCommand(Guid ScopeId, int DocumentId, int FormId, string VersionFingerprint,
    string ReportPath, string Endpoint, ImmutableArray<string> AllowedOrigins, string DateTimeParameter, short PaperSize)
{
    /// <summary>Проверяет исходный логический путь отчёта и доверенный явно заданный HTTP-адрес до сетевой работы и запуска процессов.</summary>
    public void Validate()
    {
        if (ScopeId == Guid.Empty || DocumentId <= 0 || FormId <= 0 || VersionFingerprint is not { Length: 64 } ||
            !VersionFingerprint.All(char.IsAsciiHexDigit) || ReportPath is not { Length: > 0 and <= 300 } || !ReportPath.StartsWith('/') ||
            ReportPath.Any(char.IsControl) || DateTimeParameter is not { Length: > 0 and <= 128 } || DateTimeParameter.Any(char.IsControl) ||
            AllowedOrigins.IsDefaultOrEmpty || AllowedOrigins.Length > 64 || AllowedOrigins.Any(origin => !Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
                uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.AbsolutePath != "/") ||
            !Uri.TryCreate(Endpoint, UriKind.Absolute, out var endpoint) || endpoint.Scheme is not ("http" or "https") ||
            endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 || !AllowedOrigins.Any(origin =>
                string.Equals(new Uri(origin).GetLeftPart(UriPartial.Authority), endpoint.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Unavailable or untrusted original Report2005 contract.");
    }
    /// <inheritdoc />
    public override string ToString() => nameof(ElectronicFormReportCommand);
}

/// <summary>Фактический результат отрисовки во владении, связанный с источником и удерживаемый до завершения всех заимствований печати.</summary>
public interface IElectronicFormPrintArtifact : IAsyncDisposable
{
    /// <summary>Фактический отпечаток исходного шаблона и документа, возвращённый управляемым средством отрисовки.</summary>
    string VersionFingerprint { get; }
    /// <summary>Реальная регистрация локального импорта созданного закрытого представления; не идентификатор архивного изображения.</summary>
    Guid RegistrationId { get; }
    /// <summary>Проверенное неизменное представление во владении существующего поставщика артефактов.</summary>
    IEditingArtifactLease Lease { get; }
    /// <summary>Фактические наблюдения бумаги и полей реального средства отрисовки. Null только для явно подключённых контролируемых интерфейсов.</summary>
    ElectronicFormRenderReceipt? RenderReceipt => null;
}

/// <summary>Типизированный реальный адаптер отрисовки; неподдерживаемый HTML и отсутствующий адрес отчётов явно выявляются до печати.</summary>
public interface IElectronicFormPrintRenderer
{
    /// <summary>Создаёт одно фактическое принадлежащее ему представление по точному зафиксированному источнику; принтер и аудит не затрагиваются.</summary>
    Task<IElectronicFormPrintArtifact> RenderAsync(ElectronicFormPrintFacts facts, ElectronicFormPrintTemplate template, CancellationToken token);
}
