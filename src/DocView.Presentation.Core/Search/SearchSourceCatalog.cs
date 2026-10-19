using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Идентификатор и подпись вкладки исходной категории для независимых от WPF представлений по образцу источника.</summary>
public sealed record SearchSourceCategory(int Id, string Caption);
/// <summary>Один исходный флажок или запись редактора только для сводки; пустая категория означает отсутствие флажка верхнего уровня.</summary>
/// <remarks>Caption/order come from GetOptionsInGroup and Russian resources, not inferred contract prefixes.
/// LegacyEditor records the owning source dialog; null means no child dialog in EditNode.
/// SourceType identifies the compiled behavioral reference, not a runtime type to instantiate.</remarks>
public sealed record SearchSourceCondition(string Name, string Caption, int? CategoryId, int Order,
    string? LegacyEditor, string SourceType)
{
    /// <summary>Связи выбора, которыми владеет Domain; поля редактора остаются в SearchCriterionCatalog.</summary>
    public SearchConditionRule Rule => SearchConditionRules.Find(Name)!;
}

/// <summary>Проверенный состав исходного поиска: восемь категорий, 76 прежних флажков и восстановленный входящий факс.</summary>
public static class SearchSourceCatalog
{
    /// <summary>Исходные идентификаторы групп и русские ресурсные подписи в первоначальном порядке.</summary>
    public static IReadOnlyList<SearchSourceCategory> Categories { get; } = Array.AsReadOnly(new SearchSourceCategory[]
    {
        new(0, "Документ"),
        new(1, "Изображение"),
        new(2, "Эл.Форма"),
        new(3, "Сообщения"),
        new(4, "Фин.операции"),
        new(5, "Подписи и штампы на изображении"),
        new(6, "Связи"),
        new(7, "Бухгалтерия"),
    });
    /// <summary>Неизменяемые исходные записи, включая зависимости только для сводки и условия совместимости.</summary>
    public static IReadOnlyList<SearchSourceCondition> All { get; } = Array.AsReadOnly(new SearchSourceCondition[]
    {
        new("Image.NotSpreadOutHow", "способ не отправки изображения документа из архива", null, -1, "SpreadOutHowSearchForm", "Image.NotSpreadOut.NotSpreadOutHow"),
        new("Image.NotSpreadOutWhen", "дата отправки", null, -1, "DateIntervalSearchForm", "Image.NotSpreadOut.NotSpreadOutWhen"),
        new("Image.NotSpreadOutWhere", "адрес", null, -1, "TextSearchForm", "Image.NotSpreadOut.NotSpreadOutWhere"),
        new("Image.NotSpreadOutWho", "сотрудником", null, -1, "EmployeeListSearchForm", "Image.NotSpreadOut.NotSpreadOutWho"),
        new("Image.SpreadOutHow", "способ отправки изображения документа из архива", null, -1, "SpreadOutHowSearchForm", "Image.SpreadOut.SpreadOutHow"),
        new("Image.SpreadOutWhen", "дата отправки", null, -1, "DateIntervalSearchForm", "Image.SpreadOut.SpreadOutWhen"),
        new("Image.SpreadOutWhere", "адрес", null, -1, "TextSearchForm", "Image.SpreadOut.SpreadOutWhere"),
        new("Image.SpreadOutWho", "сотрудником", null, -1, "EmployeeListSearchForm", "Image.SpreadOut.SpreadOutWho"),
        new("Image.ИзмененоХранилище", "дата занесения данных о размещении оригинала документа в хранилище", null, -1, "DateIntervalSearchForm", "Image.ИзмененоХранилище"),
        new("Image.ИзменилХранилище", "оригинал документа добавлено в хранилище сотрудником", null, -1, "EmployeeListSearchForm", "Image.ИзменилХранилище"),
        new("Image.Получено", "какое-либо изображение документа было получено по факсу", 1, 10, null, "Image.Получено"),
        new("Message.FromTo.Date", "дата отправления сообщения", null, -1, "DateIntervalSearchForm", "Message.FromTo.FromTo_Date"),
        new("Message.FromTo.Employees", "от кого и кому", null, -1, "TwoEmployeesListsSearchForm", "Message.FromTo.FromTo_Employees"),
        new("Message.Incoming.Chief", "сообщение получено мною от руководителя", null, -1, null, "Message.Incoming.Incoming_Chief"),
        new("Message.Incoming.Employee", "сообщение получено мною от подчиненных", null, -1, null, "Message.Incoming.Incoming_Employee"),
        new("Выполнен", "работа с документом завершена", null, -1, "EmployeeListSearchForm", "Document.Выполнен"),
        new("НеВыполнен", "работа с документом не завершена", null, -1, null, "Document.НеВыполнен"),
        new("КодДокумента", "код документа", 0, 0, "КодДокументаSearchForm", "Document.КодДокумента"),
        new("СтрокаПоиска", "документ", 0, 1, "Text0SearchForm", "Document.СтрокаПоиска"),
        new("ЛицаКонтрагенты", "лица-контрагенты", 0, 2, "PersonListNewSearchForm", "Document.ЛицаКонтрагенты"),
        new("ТипДокумента", "тип документа", 0, 3, "ТипДокументаSearchForm", "Document.ТипДокумента"),
        new("Название", "название документа", 0, 4, "TextSearchForm", "Document.Название"),
        new("Номер", "номер документа", 0, 5, "НомерSearchForm", "Document.Номер"),
        new("Дата", "дата документа", 0, 6, "DateIntervalSearchForm", "Document.Дата"),
        new("Описание", "описание", 0, 7, "TextListSearchForm", "Document.Описание"),
        new("ВРаботе", "документ находится в работе", 0, 8, null, "Document.ВРаботе"),
        new("Document.ChangedBy", "документ изменен сотрудником", 0, 9, "EmployeeListSearchForm", "Document.ChangedBy"),
        new("Image.Изображение", "документ имеет изображение", 1, 0, null, "Image.Изображение"),
        new("ИзображениеОтсутствует", "документ не имеет изображения", 1, 1, null, "Image.ИзображениеОтсутствует"),
        new("Image.Сохранил", "какое-либо изображение документа сохранено сотрудником", 1, 2, "EmployeeListSearchForm", "Image.Сохранил"),
        new("Image.ДатаАрхивирования", "дата сохранения какого-либо изображения документа", 1, 3, "DateIntervalSearchForm", "Image.ДатаАрхивирования"),
        new("Image.ChangedBy", "какое-либо изображение документа изменено сотрудником", 1, 4, "EmployeeListSearchForm", "Image.ChangedBy"),
        new("Image.ДатаИзменения", "дата изменения какого-либо изображения документа", 1, 5, "DateIntervalSearchForm", "Image.ДатаИзменения"),
        new("Image.Хранилище", "оригинал какого-либо изображения документа находится в хранилище", 1, 6, "ХранилищеSearchForm", "Image.Хранилище"),
        new("Image.НеВХранилище", "оригиналы всех изображений документа отсутствуют в хранилище", 1, 7, "ХранилищеSearchForm", "Image.НеВХранилище"),
        new("Image.SpreadOut", "какое-либо изображение документа было отправлено из архива", 1, 8, null, "Image.SpreadOut.SpreadOut"),
        new("Image.NotSpreadOut", "никакое изображение документа не отправлялось из архива", 1, 9, null, "Image.NotSpreadOut.NotSpreadOut"),
        new("Image.РазмерИзображения", "размер файла какого-либо изображения документа", 1, 11, "NumericIntervalSearchForm", "Image.РазмерИзображения"),
        new("Image.КоличествоСтраниц", "количество страниц в каком-либо изображении документа", 1, 12, "NumericIntervalSearchForm", "Image.КоличествоСтраниц"),
        new("Image.ТипФайлаИзображения", "тип файла какого-либо изображения документа", 1, 13, "ТипФайлаИзображенияSearchForm", "Image.ТипФайлаИзображения"),
        new("ЭлФорма", "документ имеет электронную форму", 2, 0, null, "EForm.ЭлФорма"),
        new("ЭлФормаОтсутствует", "документ не имеет электронной формы", 2, 1, null, "EForm.ЭлФормаОтсутствует"),
        new("СуммаДокумента", "сумма документа", 2, 2, "NumericIntervalSearchForm", "EForm.СуммаДокумента"),
        new("EForm.ChangedBy", "эл.форма изменена сотрудником", 2, 3, "EmployeeListSearchForm", "EForm.ChangedBy"),
        new("EForm.ChangedByMe", "эл. форма изменена мной", 2, 4, null, "EForm.ChangedByMe"),
        new("ПечатнаяФорма", "создана печатная форма", 2, 5, "ТипПечатнойФормыSearchForm", "EForm.ПечатнаяФорма"),
        new("ОтсутствуетПечатнаяФорма", "не создана печатная форма", 2, 6, "ТипПечатнойФормыSearchForm", "EForm.ОтсутствуетПечатнаяФорма"),
        new("EForm.LinkedToByCurator", "документ вытекает из договора, который курируется сотрудником", 2, 7, "EmployeeListSearchForm", "Contract.LinkedToByCurator"),
        new("EForm.LinkedToByCuratorMe", "документ вытекает из договора, который я курирую", 2, 8, null, "Contract.LinkedToByCuratorMe"),
        new("EForm.ДатаОплаты", "дата оплаты документа", 2, 9, "DateIntervalSearchForm", "EForm.ДатаОплаты"),
        new("EForm.Sing.Выполнен", "работа с документом завершена", 2, 10, "EmployeeListSearchForm", "EForm.Sign.Выполнен"),
        new("EForm.Sing.ДатаВыполнения", "дата завершения работы с документом", 2, 11, "DateIntervalSearchForm", "EForm.Sign.ДатаВыполнения"),
        new("EForm.NoSing.НеВыполнен", "работа с документом не завершена", 2, 12, null, "EForm.NoSign.НеВыполнен"),
        new("EForm.Sing.Подписан", "эл. форма подписана сотрудником", 2, 13, "EmployeeListSearchForm", "EForm.Sign.Подписан"),
        new("EForm.Sing.ПодписанМной", "эл. форма подписана мной", 2, 14, null, "EForm.Sign.ПодписанМной"),
        new("EForm.Sing.ДатаПодписания", "дата подписания эл. формы", 2, 15, "DateIntervalSearchForm", "EForm.Sign.ДатаПодписания"),
        new("EForm.NoSing.НеПодписан", "эл.форма не подписана сотрудником", 2, 16, "EmployeeListSearchForm", "EForm.NoSign.НеПодписан"),
        new("EForm.NoSing.НеПодписанМной", "эл. форма не подписана мной", 2, 17, null, "EForm.NoSign.НеПодписанМной"),
        new("Message.Incoming.By", "сообщение получено мною от сотрудника", 3, 0, "EmployeeListSearchForm", "Message.Incoming.Incoming_By"),
        new("Message.Incoming.Read", "полученное мною сообщение прочитано", 3, 1, null, "Message.Incoming.Incoming_Read"),
        new("Message.Incoming.Unread", "полученное мною сообщение не прочитано", 3, 2, null, "Message.Incoming.Incoming_Unread"),
        new("Message.Incoming.Date", "дата получения мною сообщения", 3, 3, "DateIntervalSearchForm", "Message.Incoming.Incoming_Date"),
        new("Message.Incoming.Text", "текст полученного мною сообщения", 3, 4, "TextSearchForm", "Message.Incoming.Incoming_Text"),
        new("Message.Outgoing.By", "cообщение отправлено мною сотруднику", 3, 5, "EmployeeListSearchForm", "Message.Outgoing.Outgoing_By"),
        new("Message.Outgoing.Date", "дата отправления мною сообщения", 3, 6, "DateIntervalSearchForm", "Message.Outgoing.Outgoing_Date"),
        new("Message.Outgoing.Text", "текст отправленного мною сообщения", 3, 7, "TextSearchForm", "Message.Outgoing.Outgoing_Text"),
        new("Message.FromTo", "сообщения по документу отправлялись между сотрудниками", 3, 8, null, "Message.FromTo.FromTo"),
        new("Transaction.Has", "имеются финоперации по документу", 4, 0, null, "Transaction.Финоперации"),
        new("Transaction.Hasnot", "отсутствуют финоперации по документу", 4, 1, null, "Transaction.ФиноперацииОтсутствуют"),
        new("Transaction.ДатаФиноперации", "дата создания финоперации", 4, 2, "DateIntervalSearchForm", "Transaction.ДатаФиноперации"),
        new("Transaction.ТипФиноперации", "тип финоперации", 4, 3, "ТипыФиноперацийSearchForm", "Transaction.ТипФиноперации"),
        new("Transaction.Основание", "документ является основанием для финоперации", 4, 4, null, "Transaction.ФиноперацияОснование"),
        new("Transaction.Подтверждение", "документ является подтверждением для финоперации", 4, 5, null, "Transaction.ФиноперацияПодтверждение"),
        new("Image.Sing.Подписан", "изображение подписано сотрудником", 5, 0, "EmployeeListSearchForm", "Image.Sign.Подписан"),
        new("Image.Sing.ПодписанМной", "изображение подписано мной", 5, 1, null, "Image.Sign.ПодписанМной"),
        new("Image.Sing.ДатаПодписания", "дата подписания изображения", 5, 2, "DateIntervalSearchForm", "Image.Sign.ДатаПодписания"),
        new("Image.NoSing.НеПодписан", "изображение не подписано сотрудником", 5, 3, "EmployeeListSearchForm", "Image.NoSign.НеПодписан"),
        new("Image.NoSing.НеПодписанМной", "изображение не подписано мной", 5, 4, null, "Image.NoSign.НеПодписанМной"),
        new("Image.Sing.Аннулировано", "изображение аннулировано", 5, 5, "EmployeeListSearchForm", "Image.Sign.Аннулировано"),
        new("Image.Sing.ДатаАннулирования", "дата аннулирования изображения", 5, 6, "DateIntervalSearchForm", "Image.Sign.ДатаАннулирования"),
        new("Image.NoSing.НеАннулирован", "изображение не аннулировано", 5, 7, null, "Image.NoSign.НеАннулирован"),
        new("Image.Sing.ИмеетШтампы", "изображение содержит штампы", 5, 8, null, "Image.Sign.ИмеетШтампы"),
        new("Image.NoSing.НеИмеетШтампов", "изображение не содержит штампов", 5, 9, null, "Image.NoSign.НеИмеетШтампов"),
        new("Image.Sing.УстановленДСП", "изображение для использования внутри компании", 5, 10, "EmployeeListSearchForm", "Image.Sign.УстановленДСП"),
        new("Image.NoSign.НеДСП", "изображение не помечено для использования внутри компании", 5, 11, null, "Image.NoSign.НеДСП"),
        new("СвязанСДокументом", "документ связан с другим документом", 6, 0, "LinkedDokumentSearchForm", "Links.СвязанСДокументом"),
        new("ТипОснования", "имеется документ-основание типа", 6, 1, "ТипДокументаSearchForm", "Links.ТипОснования"),
        new("НетТипаОснования", "отсутствует документ-основание типа", 6, 2, "ТипДокументаSearchForm", "Links.НетТипаОснования"),
        new("ТипВытекающего", "имеется вытекающий документ типа", 6, 3, "ТипДокументаSearchForm", "Links.ТипВытекающего"),
        new("НетТипаВытекающего", "отсутствует вытекающий документ типа", 6, 4, "ТипДокументаSearchForm", "Links.НетТипаВытекающего"),
        new("1C.Проведен", "перенесен в 1С", 7, 0, "БухгалтерииSearchForm", "_1C.Проведен"),
        new("1C.НеПроведен", "не перенесен в 1С", 7, 1, "БухгалтерииSearchForm", "_1C.НеПроведен"),
        new("Бухгалтерский", "документ бухгалтерский", 7, 2, null, "_1C.Бухгалтерский"),
    });
    /// <summary>Флажки одной категории в исходном порядке без создаваемых и внутренних параметров.</summary>
    public static IReadOnlyList<SearchSourceCondition> InCategory(int id) =>
        Array.AsReadOnly(All.Where(x => x.CategoryId == id).OrderBy(x => x.Order).ToArray());
    /// <summary>Находит точную исходную запись для сводки или редактора; неизвестный XML остаётся видимым отдельно.</summary>
    public static SearchSourceCondition? Find(string name) => All.FirstOrDefault(x => x.Name == name);
}
