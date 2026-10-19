namespace DocView.Domain;

/// <summary>Неизменные зависимости выбора из скомпилированных прежних атрибутов поиска и конструкторов.</summary>
/// <param name="Name">Exact XML contract, including historical Sing spelling.</param>
/// <param name="Main">Owning compound/storage condition; activation creates its explicitly ordered children.</param>
/// <param name="Order">Source OptionAttribute.Index within the main condition.</param>
/// <param name="SeparateWith">Content-presence condition required by this signature condition.</param>
/// <param name="Negative">Whole-condition conflicts checked before publishing a selection change.</param>
/// <param name="NegativeValues">Audited unused legacy value conflicts; never an unconditional selection veto.</param>
public sealed record SearchConditionRule(string Name, string? Main, int Order, string? SeparateWith,
    IReadOnlyList<string> Negative, IReadOnlyList<string> NegativeValues);

/// <summary>Явный граф выбора, независимый от разбора XML, SQL, рефлексии и средств интерфейса.</summary>
/// <remarks>Source SearchOptionsHandler/GetOptionsInGroup, SearchOption.GetSubOptionNames/GetExtOptions/
/// GetSepOptions and the compiled criterion constructors. Contains 90 leaf contracts and three user-selectable
/// compound conditions. Generated execution containers and FolderRules belong to other workflows.</remarks>
public static class SearchConditionRules
{
    /// <summary>Собственный граф правил только для чтения; открытие импортированного запроса не применяет его неявно.</summary>
    public static IReadOnlyList<SearchConditionRule> All { get; } = Array.AsReadOnly(new SearchConditionRule[]
    {
        R("1C.НеПроведен"),
        R("1C.Проведен"),
        R("Document.ChangedBy"),
        R("EForm.ChangedBy"),
        R("EForm.ChangedByMe"),
        R("EForm.LinkedToByCurator"),
        R("EForm.LinkedToByCuratorMe"),
        R("EForm.NoSing.НеВыполнен", separate: "ЭлФорма", negativeValues: ["EForm.Sing.Выполнен"]),
        R("EForm.NoSing.НеПодписан", separate: "ЭлФорма", negativeValues: ["EForm.Sing.Подписан", "EForm.Sing.ПодписанМной", "EForm.Sing.Выполнен"]),
        R("EForm.NoSing.НеПодписанМной", separate: "ЭлФорма", negative: ["EForm.Sing.ПодписанМной"], negativeValues: ["EForm.Sing.Подписан", "EForm.Sing.Выполнен"]),
        R("EForm.Sing.Выполнен", separate: "ЭлФорма", negativeValues: ["EForm.NoSing.НеВыполнен"]),
        R("EForm.Sing.ДатаВыполнения", separate: "ЭлФорма"),
        R("EForm.Sing.ДатаПодписания", separate: "ЭлФорма"),
        R("EForm.Sing.Подписан", separate: "ЭлФорма", negativeValues: ["EForm.NoSing.НеПодписан", "EForm.NoSing.НеПодписанМной", "EForm.NoSing.НеВыполнен"]),
        R("EForm.Sing.ПодписанМной", separate: "ЭлФорма", negative: ["EForm.NoSing.НеПодписанМной"], negativeValues: ["EForm.NoSing.НеПодписан", "EForm.NoSing.НеВыполнен"]),
        R("EForm.ДатаОплаты"),
        R("Image.ChangedBy"),
        R("Image.NoSign.НеДСП", negative: ["Image.Sing.УстановленДСП", "ИзображениеОтсутствует"]),
        R("Image.NoSing.НеАннулирован", separate: "Image.Изображение", negative: ["Image.Sing.Аннулировано"]),
        R("Image.NoSing.НеИмеетШтампов", negativeValues: ["Image.Sing.ИмеетШтампы", "Image.Sing.Подписан"]),
        R("Image.NoSing.НеПодписан", separate: "Image.Изображение", negativeValues: ["Image.Sing.Подписан", "Image.Sing.ПодписанМной"]),
        R("Image.NoSing.НеПодписанМной", separate: "Image.Изображение", negative: ["Image.Sing.ПодписанМной"], negativeValues: ["Image.Sing.Подписан"]),
        R("Image.NotSpreadOut"),
        R("Image.NotSpreadOutHow", main: "Image.NotSpreadOut", order: 3),
        R("Image.NotSpreadOutWhen", main: "Image.NotSpreadOut", order: 2),
        R("Image.NotSpreadOutWhere", main: "Image.NotSpreadOut", order: 4),
        R("Image.NotSpreadOutWho", main: "Image.NotSpreadOut", order: 1),
        R("Image.Sing.Аннулировано", separate: "Image.Изображение", negative: ["Image.NoSing.НеАннулирован"]),
        R("Image.Sing.ДатаАннулирования", separate: "Image.Изображение"),
        R("Image.Sing.ДатаПодписания", separate: "Image.Изображение"),
        R("Image.Sing.ИмеетШтампы"),
        R("Image.Sing.Подписан", separate: "Image.Изображение", negativeValues: ["Image.NoSing.НеПодписан", "Image.NoSing.НеПодписанМной"]),
        R("Image.Sing.ПодписанМной", separate: "Image.Изображение", negative: ["Image.NoSing.НеПодписанМной"], negativeValues: ["Image.NoSing.НеПодписан"]),
        R("Image.Sing.УстановленДСП", negative: ["Image.NoSign.НеДСП"]),
        R("Image.SpreadOut"),
        R("Image.SpreadOutHow", main: "Image.SpreadOut", order: 3),
        R("Image.SpreadOutWhen", main: "Image.SpreadOut", order: 2),
        R("Image.SpreadOutWhere", main: "Image.SpreadOut", order: 4),
        R("Image.SpreadOutWho", main: "Image.SpreadOut", order: 1),
        R("Image.ДатаАрхивирования"),
        R("Image.ДатаИзменения"),
        R("Image.ИзмененоХранилище", main: "Image.Хранилище", order: 2),
        R("Image.ИзменилХранилище", main: "Image.Хранилище", order: 1),
        R("Image.Изображение", negative: ["ИзображениеОтсутствует", "ОтсутствуетПечатнаяФорма"]),
        R("Image.КоличествоСтраниц"),
        R("Image.НеВХранилище"),
        R("Image.Получено", negative: ["Не было получено по факсу"]),
        R("Image.РазмерИзображения"),
        R("Image.Сохранил"),
        R("Image.ТипФайлаИзображения"),
        R("Image.Хранилище"),
        R("Message.FromTo"),
        R("Message.FromTo.Date", main: "Message.FromTo", order: 2),
        R("Message.FromTo.Employees", main: "Message.FromTo", order: 1),
        R("Message.Incoming.By"),
        R("Message.Incoming.Chief"),
        R("Message.Incoming.Date"),
        R("Message.Incoming.Employee"),
        R("Message.Incoming.Read", negative: ["Message.Incoming.Unread"]),
        R("Message.Incoming.Text"),
        R("Message.Incoming.Unread", negative: ["Message.Incoming.Read"]),
        R("Message.Outgoing.By"),
        R("Message.Outgoing.Date"),
        R("Message.Outgoing.Text"),
        R("Transaction.Has", negative: ["Transaction.Hasnot"]),
        R("Transaction.Hasnot", negative: ["Transaction.Has"]),
        R("Transaction.ДатаФиноперации"),
        R("Transaction.Основание"),
        R("Transaction.Подтверждение"),
        R("Transaction.ТипФиноперации"),
        R("Бухгалтерский"),
        R("ВРаботе"),
        R("Выполнен", negative: ["НеВыполнен"]),
        R("Дата"),
        R("ИзображениеОтсутствует", negative: ["Image.Изображение", "ПечатнаяФорма", "Image.NoSign.НеДСП"]),
        R("КодДокумента"),
        R("ЛицаКонтрагенты"),
        R("Название"),
        R("НеВыполнен", negative: ["Выполнен"]),
        R("НетТипаВытекающего"),
        R("НетТипаОснования"),
        R("Номер"),
        R("Описание"),
        R("ОтсутствуетПечатнаяФорма", negative: ["Image.Изображение"], negativeValues: ["ПечатнаяФорма"]),
        R("ПечатнаяФорма", negative: ["ИзображениеОтсутствует", "ЭлФормаОтсутствует"], negativeValues: ["ОтсутствуетПечатнаяФорма"]),
        R("СвязанСДокументом"),
        R("СтрокаПоиска"),
        R("СуммаДокумента"),
        R("ТипВытекающего"),
        R("ТипДокумента"),
        R("ТипОснования"),
        R("ЭлФорма", negative: ["ЭлФормаОтсутствует"]),
        R("ЭлФормаОтсутствует", negative: ["ЭлФорма", "ПечатнаяФорма"]),
    });
    private static readonly IReadOnlyDictionary<string, SearchConditionRule> ByName =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, SearchConditionRule>(
            All.ToDictionary(x => x.Name, StringComparer.Ordinal));
    /// <summary>Точный поиск контракта; неизвестные параметры сохраняются без выдуманных зависимостей.</summary>
    public static SearchConditionRule? Find(string name) => ByName.GetValueOrDefault(name);
    /// <summary>Явные зависимые условия в порядке исходных атрибутов, без вывода по началу имени.</summary>
    public static IReadOnlyList<SearchConditionRule> Children(string name) =>
        Array.AsReadOnly(All.Where(x => x.Main == name).OrderBy(x => x.Order).ToArray());
    private static SearchConditionRule R(string name, string? main = null, int order = 0,
        string? separate = null, string[]? negative = null, string[]? negativeValues = null) =>
        new(name, main, order, separate, Array.AsReadOnly(negative ?? []), Array.AsReadOnly(negativeValues ?? []));
}
