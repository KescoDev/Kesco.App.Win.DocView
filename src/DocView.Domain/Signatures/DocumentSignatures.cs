using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Смысл сохранённых подписей; значения являются исходным серверным контрактом, а не порядком кнопок интерфейса.</summary>
public enum DocumentSignatureKind : byte
{
    /// <summary>Обычное согласование, допустимое для изображения и электронной формы.</summary>
    Primary = 0,
    /// <summary>Завершённая работа с электронной формой; не подпись изображения.</summary>
    Final = 1,
    /// <summary>Аннулирование конкретного изображения; не операция формы всего документа.</summary>
    Annul = 2,
    /// <summary>Штамп изображения с разрешённым определением штампа и геометрией страницы.</summary>
    Stamp = 100,
    /// <summary>Отметка изображения для внутреннего использования с исходным правилом удаления только фактическим исполнителем.</summary>
    Internal = 101
}

/// <summary>Зафиксированная цель подписания; null в идентификаторе изображения означает фактическую электронную форму, а не выдуманное изображение.</summary>
public sealed record DocumentSignatureScope(DocumentReadContext Origin, int DocumentId, int? ImageId);

/// <summary>Сохранённое согласование либо строка отображения создателя и редактора из исходного контракта представления подписей.</summary>
/// <remarks>IDs -1/0 are audit rows, Kind null, never removable or history entries. Personal captions are display-only
/// and must not enter operational logs. Actual revision/geometry is in the property baseline.</remarks>
public sealed record DocumentSignatureRow(int Id, int ActorId, int EmployeeForId, DateTime At,
    DocumentSignatureKind? Kind, string Caption, string ActorCaption, string EmployeeForCaption, bool CanRemove);

/// <summary>Разрешённый выбор подписанта или замещаемого сотрудника; идентификатор не заменяет подтверждённого фактического исполнителя.</summary>
public sealed record DocumentSignatureEmployee(int Id, string Caption);

/// <summary>Одна неизменная проверка подписания точного источника, включая непрозрачные версии содержимого и транзакции поставщика.</summary>
/// <remarks>Opaque revisions are concurrency tokens only; never display, deserialize in UI or log them. Provider
/// compares full content/confirmation-transaction values before dispatch, not only timestamps; it does not promise atomic CAS. Electronic content
/// and image metadata remain distinct. Financial count includes only rows that this form confirms (DIV-073).</remarks>
public sealed record DocumentSignatureSnapshot(DocumentSignatureScope Scope, DocumentPropertySnapshot Properties,
    string ContentRevision, string FinancialRevision, int ConfirmationTransactionCount,
    ImmutableArray<DocumentSignatureRow> Rows, ImmutableArray<DocumentSignatureEmployee> Employees, short AddCapability)
{
    /// <summary>Определяет, разрешает ли исходная процедура смысловое действие в точной области содержимого.</summary>
    public bool CanAdd(DocumentSignatureKind kind) => Properties.AllowedFields == DocumentPropertyFields.All &&
        !Properties.Signatures.IsDefault && Properties.Signatures.Length < 4096 && kind switch
        {
            DocumentSignatureKind.Primary => AddCapability is 0 or 1 or 2,
            DocumentSignatureKind.Final => Scope.ImageId is null && AddCapability == 1,
            DocumentSignatureKind.Annul => Scope.ImageId is not null && AddCapability == 2,
            // Исходный адаптер штампов обеспечивает собственные права определения и геометрии при размещении и в серверных триггерах.
            DocumentSignatureKind.Stamp or DocumentSignatureKind.Internal => Scope.ImageId is not null,
            _ => false
        };

    /// <summary>Сравнивает предметные версии и возможности без переведённых имён сотрудников и названий отображения.</summary>
    public bool HasSameRevision(DocumentSignatureSnapshot other) => Scope == other.Scope && Properties.HasSameRevision(other.Properties) &&
        ContentRevision == other.ContentRevision && FinancialRevision == other.FinancialRevision &&
        ConfirmationTransactionCount == other.ConfirmationTransactionCount && AddCapability == other.AddCapability &&
        !Rows.IsDefault && !other.Rows.IsDefault && Rows.Select(x => (x.Id, x.ActorId, x.EmployeeForId, x.At, x.Kind, x.CanRemove))
            .SequenceEqual(other.Rows.Select(x => (x.Id, x.ActorId, x.EmployeeForId, x.At, x.Kind, x.CanRemove))) &&
        !Employees.IsDefault && !other.Employees.IsDefault && Employees.Select(x => x.Id).SequenceEqual(other.Employees.Select(x => x.Id));
}

/// <summary>Геометрия штампа изображения или внутренней отметки; координаты следуют исходным правилам страницы и масштаба, а не пикселям WPF.</summary>
public sealed record DocumentSignatureGeometry(int? StampId, int Page, int X, int Y, int Zoom, int Rotation);

/// <summary>Зафиксированные подписант и параметры; доверенная серверная дата и подмена фактического исполнителя не принимаются.</summary>
public sealed record DocumentSignatureIntent(DocumentSignatureKind Kind, int EmployeeForId, bool SendMessage,
    bool RemoveFromWork, DocumentSignatureGeometry? Geometry = null);

/// <summary>Чистые проверки ввода до защищённого интерфейса подписей; окончательные ограничения остаются у сервера.</summary>
public static class DocumentSignatureRules
{
    /// <summary>Проверяет обычные подписи, подписи формы и изображения, текущую принадлежность замещению и необязательную исходную геометрию штампа.</summary>
    public static bool CanAdd(DocumentSignatureSnapshot snapshot, DocumentSignatureIntent intent)
    {
        if (!Enum.IsDefined(intent.Kind) || !snapshot.CanAdd(intent.Kind) || snapshot.Employees.IsDefault ||
            !snapshot.Employees.Any(x => x.Id == intent.EmployeeForId)) return false;
        // Исходный диалог предлагает подписать с удалением только для фактического действующего лица, а не для кнопок его заместителей.
        if (intent.RemoveFromWork && intent.EmployeeForId != snapshot.Properties.ActorId) return false;
        if (intent.Kind is not (DocumentSignatureKind.Stamp or DocumentSignatureKind.Internal)) return intent.Geometry is null;
        // Источник принимает координаты и углы со знаком; фактический угол вставки штампа выбирается сервером.
        // Отрисовка штампа обрезает и преобразует геометрию без изменения правил сохраняемых координат.
        return intent.Geometry is { } g && g.Page > 0 && g.Zoom > 0 &&
            (intent.Kind == DocumentSignatureKind.Stamp ? g.StampId is > 0 : g.StampId is null);
    }

    /// <summary>Разрешает зафиксированную реальную удаляемую строку; удаление финансовых данных явно и допустимо только для окончательной подписи формы.</summary>
    public static bool CanRemove(DocumentSignatureSnapshot snapshot, int signatureId, bool removeConfirmationTransactions)
    {
        var row = snapshot.Rows.IsDefault ? null : snapshot.Rows.SingleOrDefault(x => x.Id == signatureId);
        if (snapshot.Properties.AllowedFields != DocumentPropertyFields.All || signatureId <= 0 || row?.CanRemove != true) return false;
        bool finalForm = snapshot.Scope.ImageId is null && row.Kind == DocumentSignatureKind.Final;
        if (removeConfirmationTransactions && !finalForm) return false;
        return !finalForm || snapshot.ConfirmationTransactionCount == 0 || removeConfirmationTransactions;
    }
}
