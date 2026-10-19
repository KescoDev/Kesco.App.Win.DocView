namespace DocView.Presentation.Core;

/// <summary>Подпись и значение варианта для независимых от среды полей поиска; значения сохраняют исходные договорённости XML.</summary>
public sealed record SearchEditorChoice(string Value, string Caption);
/// <summary>Одно отложенно отображаемое поле; поля-флаги удаляют атрибут при снятии флажка.</summary>
public sealed record SearchEditorField(string Attribute, string Caption, string Default = "", bool Flag = false,
    IReadOnlyList<SearchEditorChoice>? Choices = null, bool CurrentOperator = false, string? LegacyDefault = null);
/// <summary>Пользовательские метаданные условия поиска без SQL, доступа к базе, элементов управления и логики выполнения.</summary>
public sealed record SearchCriterionDescriptor(string Name, string Caption, string Group, IReadOnlyList<SearchEditorField> Fields)
{
    /// <summary>Различает одинаковые прежние подписи разных групп параметров в компактном выборе.</summary>
    public string DisplayCaption => Group + " — " + Caption;
}

/// <summary>Проверенный каталог полей исходного SearchOptionsDialog.EditNode, общий для WPF и будущего интерфейса замены.</summary>
/// <remarks>Lists ordinary conditions and family members, not generated/internal FolderRules containers.
/// Type/person catalog pickers are part of B09; ID fields remain explicit and never imply permission grants.
/// Fresh literal conditions default to contains (DIV-011); opening XML retains its stored or legacy default.</remarks>
public static class SearchCriterionCatalog
{
    /// <summary>Неизменяемые поддерживаемые описания редактора, сгруппированные по пользовательским процессам.</summary>
    public static IReadOnlyList<SearchCriterionDescriptor> All { get; } = Create();
    /// <summary>Поиск по точному договорному имени; неизвестный XML остаётся видимым и допускает явное удаление.</summary>
    public static SearchCriterionDescriptor? Find(string name) => All.FirstOrDefault(x => x.Name == name);
    private static IReadOnlyList<SearchCriterionDescriptor> Create()
    {
        var result = new List<SearchCriterionDescriptor>();
        SearchEditorField Value(string caption = "Коды через запятую (без пробелов)") => new("value", caption);
        SearchEditorField Mode() => new("mode", "Совпадение списка", "or", Choices: [new("or", "Любое (ИЛИ)"), new("and", "Все (И)")]);
        SearchEditorField Separate() => new("Separate", "Только выбранная форма/изображение", "True", Choices: [new("True", "Да"), new("False", "Любая форма или изображение")]);
        SearchEditorField Position() => new("mode", "Положение текста", "intext", Choices: [new("intext", "Содержит"), new("start", "Начинается с")], LegacyDefault: "start");
        void Add(string name, string caption, string group, params SearchEditorField[] fields) => result.Add(new(name, caption, group, fields));
        void Dates(string name, string caption, string group, bool separate = false)
        {
            SearchEditorField[] bounds = [new("min", "С даты (дд.ММ.гггг или Today)"), new("max", "По дату включительно (дд.ММ.гггг или Today)")];
            Add(name, caption, group, separate ? [.. bounds, Separate()] : bounds);
        }
        void People(string name, string caption, string group, bool separate = false, bool mine = false)
        {
            SearchEditorField[] fields = [mine ? new("value", "Код сотрудника", CurrentOperator: true) : Value(), Mode()];
            Add(name, caption, group, separate ? [.. fields, Separate()] : fields);
        }
        Add("СтрокаПоиска", "Свободная строка", "Документ", Value("Текст поиска"));
        Add("КодДокумента", "Коды документов", "Документ", Value(), Mode());
        Add("Название", "Название", "Документ", Value("Название"), new("position", "Положение текста", "contains", Choices:
            [new("contains", "Содержит"), new("prefix", "Начинается с"), new("", "Содержит (legacy)")], LegacyDefault: ""));
        Add("Номер", "Номер", "Документ", Value("Номер"), new("position", "Положение номера", "contains", Choices:
            [new("contains", "Содержит"), new("prefix", "Начинается с"), new("edges", "Начало или конец"), new("missing", "Номер отсутствует"), new("", "Начало или конец (legacy)")], LegacyDefault: ""));
        Add("Описание", "Описание", "Документ", Value("Подстроки через запятую"), Mode());
        Dates("Дата", "Дата документа", "Документ");
        Add("ВРаботе", "Находится в работе", "Документ", Value("Код сотрудника; пусто — текущий"));
        People("Document.ChangedBy", "Документ изменён сотрудниками", "Документ");
        People("Выполнен", "Документ выполнен", "Документ"); Add("НеВыполнен", "Документ не выполнен", "Документ");
        foreach (var (name, caption) in new[] { ("ТипДокумента", "Тип документа"), ("ТипОснования", "Тип основания"),
            ("НетТипаОснования", "Нет основания указанного типа"), ("ТипВытекающего", "Тип вытекающего документа"), ("НетТипаВытекающего", "Нет вытекающего указанного типа") })
            Add(name, caption, "Связи и типы", Value("Коды типов через запятую; S — похожие, C — подтипы (например 42SC)"));
        Add("СвязанСДокументом", "Связан с документом", "Связи и типы", new("ID", "Код документа"),
            new("Osnovaniya", "Искать основания", "true", Choices: [new("true", "Да"), new("false", "Нет")]),
            new("OsnovaniyaAll", "Все уровни оснований", "false", Choices: [new("true", "Да"), new("false", "Нет")]),
            new("Vytekayuschie", "Искать вытекающие", "true", Choices: [new("true", "Да"), new("false", "Нет")]),
            new("VytekayuschieAll", "Все уровни вытекающих", "false", Choices: [new("true", "Да"), new("false", "Нет")]));
        Add("ЛицаКонтрагенты", "Контрагенты", "Контрагенты", Value(), Mode(),
            new("PersonOrganization", "Организация", Flag: true), new("PersonPhysical", "Физическое лицо", Flag: true),
            new("PersonBank", "Банк", Flag: true), new("PersonCheck", "Проверенное лицо", Flag: true), new("PersonUncheck", "Непроверенное лицо", Flag: true),
            new("PersonArea", "Код территории"), new("PersonOPForma", "Код организационно-правовой формы"),
            new("PersonUsers", "Ответственные: код;имя;код;имя"), new("PersonThemes", "Типы лиц: код;имя;код;имя (или -1 — без типов)"),
            new("PersonSubThemes", "Включая подтипы лиц", Flag: true), new("PersonAnyBusinessProject", "Есть бизнес-проект", Flag: true),
            new("PersonBusinessProject", "Код бизнес-проекта"), new("PersonSubBusinessProject", "Включая подпроекты", Flag: true),
            new("PersonNullBusinessProject", "Нет бизнес-проекта", Flag: true));
        foreach (var (name, caption) in new[] { ("ЭлФорма", "Есть электронная форма"), ("ЭлФормаОтсутствует", "Нет электронной формы"),
            ("Image.Изображение", "Есть изображение"), ("ИзображениеОтсутствует", "Нет изображений"), ("Image.Получено", "Получено по факсу"),
            ("Бухгалтерский", "Бухгалтерский документ"), ("Transaction.Has", "Есть финансовая операция"), ("Transaction.Hasnot", "Нет финансовых операций"),
            ("Transaction.Основание", "Основание финансовой операции"), ("Transaction.Подтверждение", "Подтверждение финансовой операции") })
            Add(name, caption, name.StartsWith("Transaction.") || name == "Бухгалтерский" ? "Финансы" : "Содержимое");
        foreach (var (name, caption) in new[] { ("ПечатнаяФорма", "Есть печатные формы"), ("ОтсутствуетПечатнаяФорма", "Нет печатных форм") })
            Add(name, caption, "Формы", Value("Точные имена форм через точку с запятой"), Mode());
        foreach (var (name, caption) in new[] { ("СуммаДокумента", "Сумма документа"), ("Image.РазмерИзображения", "Размер сжатого изображения, байт"), ("Image.КоличествоСтраниц", "Число страниц") })
            Add(name, caption, name == "СуммаДокумента" ? "Формы" : "Изображения", new("min", "Не менее"), new("max", "Не более"));
        foreach (var (name, caption) in new[] { ("Image.Хранилище", "Изображение в хранилище"), ("Image.НеВХранилище", "Нет изображений в хранилище") })
            Add(name, caption, "Изображения", Value("Код хранилища; пусто — любое"), new("subnodes", "Включая вложенные хранилища", Flag: true));
        Add("Image.ТипФайлаИзображения", "Формат изображения", "Изображения", new SearchEditorField("value", "Формат", "3", Choices: [new("1", "TIFF"), new("2", "PDF"), new("3", "TIFF или PDF")]));
        foreach (var (name, caption) in new[] { ("Image.Сохранил", "Изображение сохранили"), ("Image.ChangedBy", "Изображение изменили"),
            ("Image.ИзменилХранилище", "Хранилище изменили"), ("EForm.ChangedBy", "Электронную форму изменили"), ("EForm.LinkedToByCurator", "Куратор договора-основания") })
            People(name, caption, name.StartsWith("Image.") ? "Изображения" : "Формы");
        People("EForm.ChangedByMe", "Электронная форма изменена мной", "Формы", mine: true);
        People("EForm.LinkedToByCuratorMe", "Я — куратор договора-основания", "Формы", mine: true);
        foreach (var (name, caption) in new[] { ("Image.ДатаАрхивирования", "Дата архивирования"), ("Image.ДатаИзменения", "Дата изменения изображения"),
            ("Image.ИзмененоХранилище", "Дата изменения хранилища"), ("EForm.ДатаОплаты", "Дата оплаты"), ("Transaction.ДатаФиноперации", "Дата финансовой операции") })
            Dates(name, caption, name.StartsWith("Image.") ? "Изображения" : "Финансы");
        foreach (var (name, caption) in new[] { ("1C.Проведен", "Проведён в бухгалтерии"), ("1C.НеПроведен", "Не проведён в бухгалтерии"), ("Transaction.ТипФиноперации", "Тип финансовой операции") })
            Add(name, caption, "Финансы", Value("Код; пусто — любой"));
        foreach (string prefix in new[] { "Image", "EForm" })
        {
            string group = prefix == "Image" ? "Подписи изображений" : "Подписи форм";
            foreach (var (suffix, caption) in new[] { ("Sing.Подписан", "Подписан"), ("NoSing.НеПодписан", "Не подписан"),
                ("Sing.ПодписанМной", "Подписан мной"), ("NoSing.НеПодписанМной", "Не подписан мной") })
                People(prefix + "." + suffix, caption, group, separate: true, mine: suffix.EndsWith("Мной"));
            Dates(prefix + ".Sing.ДатаПодписания", "Дата подписания", group, separate: true);
        }
        People("Image.Sing.Аннулировано", "Аннулировано", "Подписи изображений", separate: true);
        Dates("Image.Sing.ДатаАннулирования", "Дата аннулирования", "Подписи изображений", separate: true);
        Add("Image.NoSing.НеАннулирован", "Не аннулирован", "Подписи изображений", Separate());
        Add("Image.Sing.ИмеетШтампы", "Имеет штампы", "Подписи изображений", Value("Коды штампов через запятую"), Mode());
        Add("Image.NoSing.НеИмеетШтампов", "Не имеет штампов", "Подписи изображений", Value("Коды штампов через запятую"), Mode());
        People("Image.Sing.УстановленДСП", "Установлен ДСП", "Подписи изображений");
        Add("Image.NoSign.НеДСП", "Есть изображение без ДСП", "Подписи изображений");
        People("EForm.Sing.Выполнен", "Электронная форма выполнена", "Подписи форм");
        Dates("EForm.Sing.ДатаВыполнения", "Дата выполнения формы", "Подписи форм");
        Add("EForm.NoSing.НеВыполнен", "Электронная форма не выполнена", "Подписи форм");
        foreach (string prefix in new[] { "Image.SpreadOut", "Image.NotSpreadOut" })
        {
            string group = prefix == "Image.SpreadOut" ? "Отправлено / обработано" : "Не отправлено / не обработано";
            var methods = Enumerable.Range(1, 15).Select(mask => new SearchEditorChoice(mask.ToString(System.Globalization.CultureInfo.InvariantCulture),
                string.Join(", ", new[] { (1,"email"), (2,"выгрузка"), (4,"печать"), (8,"факс") }.Where(x => (mask & x.Item1) != 0).Select(x => x.Item2)))).ToArray();
            Add(prefix + "How", "Способ обработки", group, new SearchEditorField("value", "Способы", "15", Choices: methods));
            People(prefix + "Who", "Сотрудники", group); Dates(prefix + "When", "Дата обработки", group);
            Add(prefix + "Where", "Назначение", group, Value("Куда"), Position());
        }
        foreach (string prefix in new[] { "Message.Incoming", "Message.Outgoing" })
        {
            string group = prefix == "Message.Incoming" ? "Входящие сообщения" : "Исходящие сообщения";
            People(prefix + ".By", prefix == "Message.Incoming" ? "От кого" : "Кому", group);
            Dates(prefix + ".Date", "Дата сообщения", group); Add(prefix + ".Text", "Текст сообщения", group, Value("Текст"), Position());
        }
        Add("Message.Incoming.Read", "Прочитанные сообщения", "Входящие сообщения");
        Add("Message.Incoming.Unread", "Непрочитанные сообщения", "Входящие сообщения");
        People("Message.Incoming.Chief", "От руководителей, исключая меня", "Входящие сообщения", mine: true);
        People("Message.Incoming.Employee", "От подчинённых, исключая меня", "Входящие сообщения", mine: true);
        Add("Message.FromTo.Employees", "От кого → кому", "Сообщения между сотрудниками", Value("Коды отправителей через запятую"), new("value2", "Коды получателей через запятую"));
        Dates("Message.FromTo.Date", "Дата сообщения", "Сообщения между сотрудниками");
        return result.AsReadOnly();
    }
}
