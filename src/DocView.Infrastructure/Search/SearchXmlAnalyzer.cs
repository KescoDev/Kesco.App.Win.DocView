using System.Globalization;
using System.Xml.Linq;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Разбор проверенных критериев документов, лиц, изображений, подписей, форм, сообщений, финансов и связей.</summary>
/// <remarks>Uses audited ListOption/DateOption semantics. Unknown/invalid conditions are retained in the review;
/// the Application-facing result cannot authorize dropping them. XML repair occurs first. No I/O or SQL execution.
/// All allocations are bounded by the adapter input limit and 128 executable criteria; callers may run this pure
/// CPU work on their single search worker. Unknown/internal criteria remain reviewable; no silent omission.</remarks>
public sealed class SearchXmlAnalyzer(ILegacySearchXmlAdapter adapter) : ISearchXmlAnalyzer
{
    /// <inheritdoc />
    public SearchXmlAnalysis Analyze(string xml, DateTime today)
    {
        var normalized = adapter.Normalize(xml);
        if (!normalized.ParsedOptions)
            return new(normalized, false, [], [], "XML невалиден или превышает допустимый размер/структуру. Исправьте исходный текст; условия не удалены.");
        // Адаптер уже отклонил DTD и ограничил точный разбираемый кандидат.
        var options = XDocument.Parse(normalized.Xml).Root!.Elements().ToArray();
        if (options.Length > 128)
            return new(normalized, false, [], [], "Поддерживается не более 128 условий в одном запросе. Исходный XML сохранён.");
        var criteria = new List<DocumentCriterion>(); var review = new List<SearchCriterionReview>();
        var handled = new HashSet<int>();
        for (int i = 0; i < options.Length; i++)
        {
            if (handled.Contains(i)) continue;
            var option = options[i]; string name = (string?)option.Attribute("name") ?? "(без имени)";
            try
            {
                if (name == "СтрокаПоиска")
                {
                    var free = new FreeSearchCriterion((string?)option.Attribute("value") ?? "");
                    criteria.Add(free);
                    review.Add(new(i + 1, name, null) { FreeInput = free.Input });
                    continue;
                }
                string? signatureFamily = SignatureFamily(name);
                if (signatureFamily is not null)
                {
                    var members = options.Select((node, index) => (node, index))
                        .Where(x => SignatureFamily((string?)x.node.Attribute("name") ?? "") == signatureFamily).ToArray();
                    foreach (var member in members) handled.Add(member.index);
                    name = signatureFamily;
                    criteria.Add(ParseSignatureGroup(signatureFamily, members.Select(x => x.node).ToArray(), today.Date));
                    review.Add(new(i + 1, name, null));
                    continue;
                }
                string? messageFamily = MessageFamily(name);
                if (messageFamily is not null)
                {
                    var members = options.Select((node, index) => (node, index))
                        .Where(x => MessageFamily((string?)x.node.Attribute("name") ?? "") == messageFamily).ToArray();
                    foreach (var member in members) handled.Add(member.index);
                    name = messageFamily;
                    criteria.Add(ParseMessage(messageFamily, members.Select(x => x.node).ToArray(), today.Date));
                    review.Add(new(i + 1, name, null));
                    continue;
                }
                string? family = DistributionFamily(name);
                if (family is not null)
                {
                    var members = options.Select((node, index) => (node, index))
                        .Where(x => DistributionFamily((string?)x.node.Attribute("name") ?? "") == family).ToArray();
                    foreach (var member in members) handled.Add(member.index);
                    name = family;
                    criteria.Add(ParseDistribution(family, members.Select(x => x.node).ToArray(), today.Date));
                    review.Add(new(i + 1, name, null));
                    continue;
                }
                DocumentCriterion? criterion = name switch
                {
                    "КодДокумента" => ParseIds(option),
                    "Дата" => ParseDate(option, today.Date),
                    "ВРаботе" => ParseWork(option),
                    // Проверенное переопределение заголовка формирует contains для обоих прежних режимов, в отличие от общего TextOption.
                    "Название" => ParseTitle(option),
                    "Номер" => ParseNumber(option),
                    "Описание" => new DocumentDescriptionCriterion((string?)option.Attribute("value") ?? "",
                        string.Equals((string?)option.Attribute("mode"), "and", StringComparison.OrdinalIgnoreCase)),
                    "ТипДокумента" => ParseTypes(option),
                    "ЛицаКонтрагенты" => ParsePeople(option),
                    "СвязанСДокументом" => new DocumentRelationCriterion(int.Parse((string?)option.Attribute("ID") ?? "", NumberStyles.None, CultureInfo.InvariantCulture),
                        ParseLegacyBoolean(option, "Osnovaniya", true), ParseLegacyBoolean(option, "OsnovaniyaAll", false),
                        ParseLegacyBoolean(option, "Vytekayuschie", true), ParseLegacyBoolean(option, "VytekayuschieAll", false)),
                    "ТипОснования" or "ТипВытекающего" or "НетТипаОснования" or "НетТипаВытекающего" => new LinkedDocumentTypeCriterion(
                        name is "ТипОснования" or "НетТипаОснования", name is "ТипОснования" or "ТипВытекающего",
                        string.IsNullOrEmpty((string?)option.Attribute("value")) ? null : ParseTypes(option)),
                    "Document.ChangedBy" or "EForm.ChangedBy" or "EForm.ChangedByMe" => new RecordedEditorCriterion(name != "Document.ChangedBy",
                        name == "EForm.ChangedByMe" ? [ParseSingleEmployee(option)] : ParseIds(option).Ids, name == "EForm.ChangedByMe"),
                    "СуммаДокумента" => new FormAmountCriterion(ParseAmountBound(option, "min"), ParseAmountBound(option, "max")),
                    "EForm.ДатаОплаты" => new PaymentDateCriterion(ParseRequiredDate(option, today.Date)),
                    "EForm.LinkedToByCurator" or "EForm.LinkedToByCuratorMe" => new ContractCuratorCriterion(
                        name == "EForm.LinkedToByCuratorMe" ? [ParseSingleEmployee(option)] :
                            string.IsNullOrEmpty((string?)option.Attribute("value")) ? null : ParseIds(option).Ids),
                    "Бухгалтерский" => new AccountingDocumentCriterion(),
                    "1C.Проведен" or "1C.НеПроведен" => new AccountingPostingCriterion(name == "1C.Проведен", ParseOptionalNumericValue(option)),
                    "Transaction.Has" or "Transaction.Hasnot" => new FinancialOperationCriterion(exists: name == "Transaction.Has"),
                    "Transaction.Основание" => new FinancialOperationCriterion(FinancialDocumentRole.Basis),
                    "Transaction.Подтверждение" => new FinancialOperationCriterion(FinancialDocumentRole.Confirmation),
                    "Transaction.ТипФиноперации" => new FinancialOperationCriterion(typeId: ParseOptionalNumericValue(option)),
                    "Transaction.ДатаФиноперации" => new FinancialOperationCriterion(date: ParseRequiredDate(option, today.Date)),
                    "Image.Sing.Подписан" or "Image.Sing.ПодписанМной" or "Image.NoSing.НеПодписан" or "Image.NoSing.НеПодписанМной" or
                    "Image.Sing.ДатаПодписания" or "Image.Sing.ИмеетШтампы" or "Image.NoSing.НеИмеетШтампов" or
                    "Image.Sing.УстановленДСП" or "Image.NoSign.НеДСП" or "Image.NoSing.НеАннулирован" or
                    "EForm.Sing.Подписан" or "EForm.Sing.ПодписанМной" or "EForm.NoSing.НеПодписан" or "EForm.NoSing.НеПодписанМной" or
                    "EForm.Sing.ДатаПодписания" or "EForm.NoSing.НеВыполнен" => ParseSignature(option, name, today.Date),
                    "ПечатнаяФорма" or "ОтсутствуетПечатнаяФорма" => new PrintedFormCriterion(name == "ПечатнаяФорма",
                        (string?)option.Attribute("value") ?? "", string.Equals((string?)option.Attribute("mode"), "and", StringComparison.OrdinalIgnoreCase)),
                    "Выполнен" => ParseCompletion(option),
                    "НеВыполнен" => new DocumentCompletionCriterion(false),
                    "Image.Хранилище" or "Image.НеВХранилище" => options.Count(x => (string?)x.Attribute("name") == name) == 1
                        ? ParseStorage(option, name == "Image.НеВХранилище") : throw new FormatException(),
                    "Image.Сохранил" or "Image.ChangedBy" or "Image.ИзменилХранилище" =>
                        name == "Image.ИзменилХранилище" && string.IsNullOrEmpty((string?)option.Attribute("value"))
                            ? new ImageFormatCriterion(StoredImageFormatSelection.Any)
                            : new ImageActorCriterion(name switch { "Image.Сохранил" => ImageActorRole.Creator,
                                "Image.ChangedBy" => ImageActorRole.Editor, _ => ImageActorRole.StorageEditor },ParseIds(option).Ids),
                    "Image.ДатаАрхивирования" or "Image.ДатаИзменения" or "Image.ИзмененоХранилище" =>
                        name == "Image.ИзмененоХранилище" && string.IsNullOrEmpty((string?)option.Attribute("min")) && string.IsNullOrEmpty((string?)option.Attribute("max"))
                            ? new ImageFormatCriterion(StoredImageFormatSelection.Any)
                            : new ImageDateCriterion(name switch { "Image.ДатаАрхивирования" => ImageDateRole.Archived,
                                "Image.ДатаИзменения" => ImageDateRole.Modified, _ => ImageDateRole.StorageModified },ParseRequiredDate(option,today.Date)),
                    "Image.РазмерИзображения" or "Image.КоличествоСтраниц" => options.Count(x => (string?)x.Attribute("name") == name) == 1
                        ? new ImageRangeCriterion(name == "Image.РазмерИзображения" ? ImageMeasurement.SizeBytes : ImageMeasurement.Pages,
                            ParseImageBound(option,"min"),ParseImageBound(option,"max")) : throw new FormatException(),
                    "Image.ТипФайлаИзображения" => options.Count(x => (string?)x.Attribute("name") == name) == 1
                        ? new ImageFormatCriterion(((string?)option.Attribute("value") ?? "") switch
                        { "1" => StoredImageFormatSelection.Tiff, "2" => StoredImageFormatSelection.Pdf,
                            "" or "0" or "3" => StoredImageFormatSelection.Any, _ => throw new FormatException() }) : throw new FormatException(),
                    "Image.Получено" => new IncomingFaxCriterion(),
                    "ЭлФорма" => new DocumentContentCriterion(DocumentContentKind.ElectronicForm, true),
                    "ЭлФормаОтсутствует" => new DocumentContentCriterion(DocumentContentKind.ElectronicForm, false),
                    "Image.Изображение" => new DocumentContentCriterion(DocumentContentKind.Image, true),
                    "ИзображениеОтсутствует" or "Image.ИзображениеОтсутствует" => new DocumentContentCriterion(DocumentContentKind.Image, false),
                    _ => null
                };
                if (criterion is null) review.Add(new(i + 1, name, "Условие пока не поддерживается новой реализацией."));
                else { criteria.Add(criterion); review.Add(new(i + 1, name, null)); }
            }
            catch (Exception error) when (error is ArgumentException or FormatException or OverflowException)
            { review.Add(new(i + 1, name, "Невалидное значение XML-условия.")); }
        }
        if (criteria.OfType<DocumentIdsCriterion>().Sum(x => x.Ids.Count) + criteria.OfType<ImageDistributionCriterion>().Sum(x => x.Employees.Count) +
            criteria.OfType<DocumentCompletionCriterion>().Sum(x => x.Employees.Count) + criteria.OfType<DocumentTypeCriterion>().Sum(x => x.Selections.Count) + criteria.OfType<ImageActorCriterion>().Sum(x=>x.Employees.Count) +
            criteria.OfType<MessageSearchCriterion>().Sum(x => x.Senders.Count + x.Recipients.Count) +
            criteria.OfType<RecordedEditorCriterion>().Sum(x => x.Employees.Count) + criteria.OfType<ContractCuratorCriterion>().Sum(x => x.Employees.Count) +
            criteria.OfType<LinkedDocumentTypeCriterion>().Sum(x => x.Types?.Selections.Count ?? 0) +
            criteria.OfType<SignatureSearchCriterion>().Sum(x => x.Ids.Count) +
            criteria.OfType<PersonSearchCriterion>().Sum(x => x.Ids.Count + (x.Attributes?.ResponsibleEmployees.Count ?? 0) + (x.Attributes?.Themes.Count ?? 0)) > 10000)
            return new(normalized, false, [], review.AsReadOnly(), "Суммарно допускается не более 10000 кодов. Исходный XML сохранён.");
        if (criteria.OfType<FreeSearchCriterion>().Sum(x => x.Input.Tokens.Count) > 128)
            return new(normalized, false, [], review.AsReadOnly(), "Свободный поиск содержит более 128 фрагментов. Исходный XML сохранён.");
        if (criteria.OfType<DocumentDescriptionCriterion>().Sum(x => x.Terms.Count) > 128)
            return new(normalized, false, [], review.AsReadOnly(), "Поиск описания содержит более 128 фрагментов. Исходный XML сохранён.");
        if (criteria.OfType<PrintedFormCriterion>().Sum(x => x.Names.Count) > 128)
            return new(normalized, false, [], review.AsReadOnly(), "Поиск печатных форм содержит более 128 имён. Исходный XML сохранён.");
        return new(normalized, true, criteria.AsReadOnly(), review.AsReadOnly(), null);
    }

    /// <summary>Сохраняет признаки непустых атрибутов PersonListOption и приоритет проекта; отображаемые имена остаются только в исходном XML.</summary>
    private static PersonSearchCriterion ParsePeople(XElement option)
    {
        string Value(string attribute) => (string?)option.Attribute(attribute) ?? "";
        bool Has(string attribute) => Value(attribute).Length > 0;
        string[] flags = ["PersonOrganization","PersonPhysical","PersonBank","PersonCheck","PersonUncheck",
            "PersonArea","PersonUsers","PersonOPForma","PersonThemes","PersonAnyBusinessProject","PersonBusinessProject","PersonNullBusinessProject"];
        if (!flags.Any(Has))
        {
            var ids = ParseIds(option);
            return new(ids.Ids, ids.RequireAll);
        }
        int? Id(string attribute) => Has(attribute) ? int.Parse(Value(attribute), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : null;
        IReadOnlyList<int> Pairs(string attribute)
        {
            string value = Value(attribute);
            if (value.Length == 0 || attribute == "PersonThemes" && value == "-1") return [];
            var parts = value.Split(';');
            if (parts.Length % 2 != 0 || parts.Length > 20000) throw new FormatException();
            var ids = parts.Where((_, index) => index % 2 == 0).ToArray();
            // Имена могут содержать запятые; разбираются только позиции идентификаторов. Исходные атрибуты не переписываются.
            return ParseIds(new XElement("Option", new XAttribute("value", string.Join(',', ids)))).Ids;
        }
        var users = Pairs("PersonUsers");
        if (Has("PersonUsers") && users.Count == 0) throw new FormatException();
        var project = Has("PersonAnyBusinessProject") ? PersonProjectFilter.Assigned : Has("PersonBusinessProject")
            ? PersonProjectFilter.Selected : Has("PersonNullBusinessProject") ? PersonProjectFilter.Unassigned : PersonProjectFilter.None;
        return new(new PersonAttributeFilters(Has("PersonOrganization"), Has("PersonPhysical"), Has("PersonBank"),
            Has("PersonCheck") == Has("PersonUncheck") ? null : Has("PersonCheck"), Id("PersonArea"), Id("PersonOPForma"),
            users, Has("PersonThemes"), Pairs("PersonThemes"), Has("PersonThemes") && Value("PersonThemes") != "-1" && Has("PersonSubThemes"),
            project, project == PersonProjectFilter.Selected ? Id("PersonBusinessProject") : null,
            project == PersonProjectFilter.Selected && Has("PersonSubBusinessProject")));
    }

    /// <summary>Сохраняет точное написание "True" для SearchOption.IsSeparate; отсутствие означает true.</summary>
    private static bool IsSeparate(XElement option) => option.Attribute("Separate") is null || (string?)option.Attribute("Separate") == "True";

    /// <summary>Только пары исполнителя и даты завершения или аннулирования разделяют одну запись подписи в прежних создаваемых контейнерах.</summary>
    private static string? SignatureFamily(string name) => name switch
    {
        "Image.Sign" or "Image.Sing.Аннулировано" or "Image.Sing.ДатаАннулирования" => "Image.Sign",
        "EForm.Sing" or "EForm.Sing.Выполнен" or "EForm.Sing.ДатаВыполнения" => "EForm.Sing",
        _ => null
    };

    /// <summary>Атомарно разбирает группу одной подписи; неверные авторы и даты не исчезают за созданным контейнером.</summary>
    private static SignatureSearchCriterion ParseSignatureGroup(string family, XElement[] options, DateTime today)
    {
        if (options.GroupBy(x => (string?)x.Attribute("name")).Any(group => group.Count() > 1)) throw new FormatException();
        bool image = family == "Image.Sign";
        string actorName = image ? "Image.Sing.Аннулировано" : "EForm.Sing.Выполнен";
        string dateName = image ? "Image.Sing.ДатаАннулирования" : "EForm.Sing.ДатаВыполнения";
        var actor = options.SingleOrDefault(x => (string?)x.Attribute("name") == actorName);
        var date = options.SingleOrDefault(x => (string?)x.Attribute("name") == dateName);
        if (actor is null && date is null) throw new FormatException();
        var ids = actor is null || string.IsNullOrEmpty((string?)actor.Attribute("value")) ? null : ParseIds(actor);
        return new(image ? SignatureSearchKind.Annulment : SignatureSearchKind.Completion,
            image ? SignatureSearchScope.Image : SignatureSearchScope.Document, ids: ids?.Ids, requireAll: ids?.RequireAll ?? false,
            date: date is null ? null : ParseRequiredDate(date, today),
            includeFormCompletion: image && (actor is not null && !IsSeparate(actor) || date is not null && !IsSeparate(date)),
            oneSignature: true);
    }

    /// <summary>Сопоставляет проверенные независимые параметры подписи, включая несимметричные прежние отрицательные области формы.</summary>
    private static SignatureSearchCriterion ParseSignature(XElement option, string name, DateTime today)
    {
        bool image = name.StartsWith("Image.", StringComparison.Ordinal);
        bool negative = name.Contains(".Не", StringComparison.Ordinal);
        bool separate = IsSeparate(option);
        if (name == "Image.NoSign.НеДСП") return new(SignatureSearchKind.UnrestrictedImage);
        if (name == "Image.NoSing.НеАннулирован") return new(SignatureSearchKind.NotAnnulled,
            requireMainImage: true, includeFormCompletion: !separate);
        if (name == "EForm.NoSing.НеВыполнен") return new(SignatureSearchKind.Completion, exists: false);
        bool dateOnly = name.EndsWith(".ДатаПодписания", StringComparison.Ordinal);
        bool stamp = name.EndsWith(".ИмеетШтампы", StringComparison.Ordinal) || name.EndsWith(".НеИмеетШтампов", StringComparison.Ordinal);
        bool restriction = name == "Image.Sing.УстановленДСП";
        bool my = name.EndsWith("Мной", StringComparison.Ordinal);
        var ids = dateOnly ? null : my ? new DocumentIdsCriterion([ParseSingleEmployee(option)])
            : string.IsNullOrEmpty((string?)option.Attribute("value")) ? null : ParseIds(option);
        var scope = stamp || restriction ? SignatureSearchScope.Any : image
            ? separate ? SignatureSearchScope.Image : SignatureSearchScope.Any
            // Отрицательные списки форм игнорируют Separate: непустой выбирает подписи документа, пустой — все.
            : negative ? ids is null ? SignatureSearchScope.Any : SignatureSearchScope.Document
            : separate ? SignatureSearchScope.Document : SignatureSearchScope.Any;
        return new(stamp ? SignatureSearchKind.Stamp : restriction ? SignatureSearchKind.Restriction
                : image ? SignatureSearchKind.ExceptRestriction : SignatureSearchKind.Any,
            scope, exists: !negative, ids: ids?.Ids, requireAll: ids?.RequireAll ?? false,
            date: dateOnly ? ParseRequiredDate(option, today) : null, requireMainImage: image && negative);
    }

    /// <summary>Сохраняет исходные значения KBoolean для отсутствующих и нераспознанных прежних признаков связи.</summary>
    private static bool ParseLegacyBoolean(XElement option, string attribute, bool defaultValue) =>
        ((string?)option.Attribute(attribute) ?? "").ToLowerInvariant() switch { "true" => true, "false" => false, _ => defaultValue };

    /// <summary>MyOption хранит один явный идентификатор; несколько значений и отсутствие требуют проверки XML.</summary>
    private static int ParseSingleEmployee(XElement option)
    {
        var ids = ParseIds(option).Ids;
        if (ids.Count != 1) throw new FormatException();
        return ids[0];
    }

    /// <summary>Читает явные десятичные суммы в неизменном формате без угадывания разделителей и перезаписи исходного XML.</summary>
    private static decimal? ParseAmountBound(XElement option, string attribute)
    {
        string value = (string?)option.Attribute(attribute) ?? "";
        return value.Length == 0 ? null : decimal.Parse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    }

    /// <summary>Пустое значение означает отсутствие необязательного фильтра каталога; явный ноль отличается от отсутствия.</summary>
    private static int? ParseOptionalNumericValue(XElement option)
    {
        string value = (string?)option.Attribute("value") ?? "";
        if (value.Length == 0) return null;
        if (value.Length > 9 || value.Any(c => c is < '0' or > '9')) throw new FormatException();
        return int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
    }

    /// <summary>Распознаёт только проверенные поля сообщения, оставляя неизвестные похожие условия для проверки.</summary>
    private static string? MessageFamily(string name) => name switch
    {
        "Message.Incoming" or "Message.Incoming.By" or "Message.Incoming.Date" or "Message.Incoming.Text" or
            "Message.Incoming.Read" or "Message.Incoming.Unread" or "Message.Incoming.Chief" or "Message.Incoming.Employee" => "Message.Incoming",
        "Message.Outgoing" or "Message.Outgoing.By" or "Message.Outgoing.Date" or "Message.Outgoing.Text" => "Message.Outgoing",
        "Message.FromTo" or "Message.FromTo.Employees" or "Message.FromTo.Date" => "Message.FromTo",
        _ => null
    };

    /// <summary>Проверяет каждый подфильтр до создания критерия одного сообщения; неверный фильтр не исчезает.</summary>
    private static MessageSearchCriterion ParseMessage(string family, XElement[] options, DateTime today)
    {
        if (options.All(x => (string?)x.Attribute("name") == family)) throw new FormatException();
        if (options.GroupBy(x => (string?)x.Attribute("name")).Any(group => group.Count() > 1)) throw new FormatException();
        XElement? Part(string suffix) => options.SingleOrDefault(x => (string?)x.Attribute("name") == family + suffix);
        IReadOnlyList<int>? People(XElement? node, string attribute = "value")
        {
            string value = (string?)node?.Attribute(attribute) ?? "";
            return value.Length == 0 ? null : ParseIds(new XElement("Option", new XAttribute("value", value))).Ids;
        }
        var when = Part(".Date");
        var bounds = when is null ? null : family == "Message.FromTo" ? ParseDate(when, today) : ParseRequiredDate(when, today);
        // В отличие от входящих и исходящих, прежний FromTo намеренно игнорирует незаданный диапазон дат.
        if (family == "Message.FromTo" && bounds?.Missing == true) bounds = null;
        var textOption = Part(".Text");
        string text = (string?)textOption?.Attribute("value") ?? "";
        if (textOption is not null && text.Length == 0) throw new FormatException();
        int? Exclusion(string suffix)
        {
            var node = Part(suffix);
            return node is null ? null : int.Parse((string?)node.Attribute("value") ?? "", NumberStyles.None, CultureInfo.InvariantCulture);
        }
        var both = Part(".Employees");
        return new(family switch { "Message.Incoming" => MessageSearchScope.Incoming, "Message.Outgoing" => MessageSearchScope.Outgoing, _ => MessageSearchScope.FromTo },
            family == "Message.FromTo" ? People(both) : family == "Message.Incoming" ? People(Part(".By")) : null,
            family == "Message.FromTo" ? People(both, "value2") : family == "Message.Outgoing" ? People(Part(".By")) : null,
            bounds, text, string.Equals((string?)textOption?.Attribute("mode"), "intext", StringComparison.OrdinalIgnoreCase),
            Part(".Read") is not null, Part(".Unread") is not null, Exclusion(".Chief"), Exclusion(".Employee"));
    }

    /// <summary>Обязательные параметры даты изображения не становятся неограниченными скрыто при отсутствии обеих границ.</summary>
    private static DocumentDateCriterion ParseRequiredDate(XElement option,DateTime today)
    {
        if (string.IsNullOrEmpty((string?)option.Attribute("min")) && string.IsNullOrEmpty((string?)option.Attribute("max"))) throw new FormatException();
        return ParseDate(option,today);
    }

    /// <summary>Читает явную целочисленную границу без удаления пунктуации, округления дробей и угадывания единиц байтов.</summary>
    private static int? ParseImageBound(XElement option, string attribute)
    {
        string value = (string?)option.Attribute(attribute) ?? "";
        return value.Length == 0 ? null : int.Parse(value,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture);
    }

    /// <summary>Пустое и нулевое хранилище означают любое назначенное место; неверные идентификаторы требуют проверки, а не расширения поиска.</summary>
    /// <remarks>Duplicate storage options are reviewed as invalid instead of silently taking the first as legacy does.
    /// Negative storage never expands subnodes. Original XML and unused attributes remain unchanged.</remarks>
    private static ImageStorageCriterion ParseStorage(XElement option, bool excluded)
    {
        string value = (string?)option.Attribute("value") ?? "";
        if (value.Length > 9 || value.Any(c => c is < '0' or > '9')) throw new FormatException();
        int id = value.Length == 0 ? 0 : int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
        bool descendants = !excluded && string.Equals((string?)option.Attribute("subnodes"), "true", StringComparison.OrdinalIgnoreCase);
        return new(id, descendants, excluded);
    }

    /// <summary>Читает прежние числовые идентификаторы с необязательными признаками S, затем C без перезаписи и потери неверных элементов.</summary>
    /// <remarks>Legacy type criteria always union entries regardless of mode. DIV-018 preserves differing flags;
    /// catalog expansion occurs at execution. Parsing never makes database calls or discards invalid selectors.</remarks>
    private static DocumentTypeCriterion ParseTypes(XElement option)
    {
        string value = (string?)option.Attribute("value") ?? "";
        var parts = value.Split(',');
        if (parts.Length > 10000) throw new FormatException();
        return new(parts.Select(part =>
        {
            var digits = part.AsSpan();
            bool children = digits.EndsWith("C", StringComparison.OrdinalIgnoreCase);
            if (children) digits = digits[..^1];
            bool similar = digits.EndsWith("S", StringComparison.OrdinalIgnoreCase);
            if (similar) digits = digits[..^1];
            if (digits.Length is < 1 or > 9) throw new FormatException();
            foreach (char c in digits) if (c is < '0' or > '9') throw new FormatException();
            return new DocumentTypeSelection(int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture), similar, children);
        }).ToArray());
    }

    /// <summary>Пустой автор завершения не ограничивает поиск; AND применяется к полным условиям каждого автора.</summary>
    private static DocumentCompletionCriterion ParseCompletion(XElement option)
    {
        var people = string.IsNullOrEmpty((string?)option.Attribute("value")) ? null : ParseIds(option);
        return new(true, people?.Ids, people?.RequireAll ?? false);
    }

    /// <summary>Сохраняет строгий прежний синтаксис XML ID и режим списка AND/OR; обычный текст идентификаторов имеет отдельный редактор.</summary>
    private static DocumentIdsCriterion ParseIds(XElement option)
    {
        string value = (string?)option.Attribute("value") ?? "";
        var parts = value.Split(',');
        if (parts.Length > 10000 || parts.Any(p => p.Length is < 1 or > 10 || p[0] is < '1' or > '9' || p.Any(c => c is < '0' or > '9')))
            throw new FormatException();
        return new(parts.Select(p => int.Parse(p, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray(),
            string.Equals((string?)option.Attribute("mode"), "and", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Определяет режим даты по min/max, как MinMaxOption; верхний день включается границей следующего дня.</summary>
    private static DocumentDateCriterion ParseDate(XElement option, DateTime today)
    {
        string min = (string?)option.Attribute("min") ?? "", max = (string?)option.Attribute("max") ?? "";
        bool interval = min.Length != 0 && max.Length != 0 && min != max;
        DateTime Parse(string value) => value == "Today" && !interval ? today :
            DateTime.ParseExact(value, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None);
        return new(min.Length == 0 ? null : Parse(min), max.Length == 0 ? null : Parse(max).AddDays(1));
    }

    /// <summary>Пустое значение означает выполняющего оператора; неверные явные значения требуют проверки, а не подстановки.</summary>
    private static DocumentWorkCriterion ParseWork(XElement option)
    {
        string value = (string?)option.Attribute("value") ?? "";
        return new(value.Length == 0 ? null : int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture));
    }

    /// <summary>Сохраняет прежний поиск вхождения названия; только новая явная позиция включает буквальное начало строки.</summary>
    private static DocumentTextCriterion ParseTitle(XElement option)
    {
        var position = ((string?)option.Attribute("position")) switch
        {
            null or "" or "contains" => DocumentTextPosition.Contains,
            "prefix" => DocumentTextPosition.Prefix,
            _ => throw new FormatException("Unknown title position.")
        };
        return new(DocumentTextField.Title, (string?)option.Attribute("value") ?? "", position);
    }

    /// <summary>Сохраняет прежние края и mode=no, пока новая явная позиция не выберет буквальное вхождение, начало строки или отсутствие.</summary>
    private static DocumentTextCriterion ParseNumber(XElement option)
    {
        string value = (string?)option.Attribute("value") ?? "";
        string? position = (string?)option.Attribute("position");
        bool missing = position == "missing" || position is null && value.Length == 0 && string.Equals((string?)option.Attribute("mode"), "no", StringComparison.OrdinalIgnoreCase);
        return new(DocumentTextField.Number, value, position switch
        {
            null or "edges" or "missing" => DocumentTextPosition.PrefixOrSuffix,
            "contains" => DocumentTextPosition.Contains, "prefix" => DocumentTextPosition.Prefix,
            _ => throw new FormatException()
        }, missing);
    }

    /// <summary>Только пять точных имён образуют группу распространения; неизвестные похожие параметры остаются для проверки.</summary>
    private static string? DistributionFamily(string name)
    {
        foreach (string prefix in new[] { "Image.SpreadOut", "Image.NotSpreadOut" })
            if (name == prefix || name == prefix + "Who" || name == prefix + "When" || name == prefix + "How" || name == prefix + "Where")
                return prefix;
        return null;
    }

    /// <summary>Атомарно проверяет группу: неверный подфильтр не исчезает при выполнении родительского условия.</summary>
    private static ImageDistributionCriterion ParseDistribution(string family, XElement[] options, DateTime today)
    {
        if (options.GroupBy(x => (string?)x.Attribute("name")).Any(group => group.Count() > 1)) throw new FormatException();
        XElement? Part(string suffix) => options.SingleOrDefault(x => (string?)x.Attribute("name") == family + suffix);
        var how = Part("How") ?? throw new FormatException();
        string value = (string?)how.Attribute("value") ?? "";
        int mask = value.Length == 0 ? 0 : int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
        if (mask == 0) mask = (int)ImageDistributionChannel.All;
        var who = Part("Who");
        var people = who is null || string.IsNullOrEmpty((string?)who.Attribute("value")) ? null : ParseIds(who);
        var when = Part("When"); var bounds = when is null ? null : ParseDate(when, today);
        var where = Part("Where");
        return new((ImageDistributionChannel)mask, family == "Image.NotSpreadOut", people?.Ids, people?.RequireAll ?? false,
            bounds?.From, bounds?.Until, (string?)where?.Attribute("value") ?? "",
            string.Equals((string?)where?.Attribute("mode"), "intext", StringComparison.OrdinalIgnoreCase));
    }
}
