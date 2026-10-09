namespace DocView.Presentation.Core;

/// <summary>Reviewed UI captions only; SQL captions, document values and wire serialization never pass through this catalog.</summary>
public static class UiTextCatalog
{
    private static readonly IReadOnlyDictionary<string, Dictionary<string,string>> Legacy = LoadLegacy();
    private static IReadOnlyDictionary<string, Dictionary<string,string>> LoadLegacy()
    {
        using var stream = typeof(UiTextCatalog).Assembly.GetManifestResourceStream("DocView.Presentation.Core.Preferences.LegacyUiCaptions.json")
            ?? throw new InvalidDataException("Missing compiled UI caption resource.");
        return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, Dictionary<string,string>>>(stream)
            ?? throw new InvalidDataException("Invalid compiled UI caption resource.");
    }
    private static readonly IReadOnlyDictionary<string, (string English, string Estonian)> Captions =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["Загрузка документов"] = ("Document loading", "Dokumentide laadimine"),
            ["Отображение факсов"] = ("Fax display settings", "Fakside kuvamise seaded"),
            ["Входящие: только несохранённые факсы"] = ("Incoming: unsaved faxes only", "Sissetulevad: ainult salvestamata faksid"),
            ["Исходящие: только несохранённые факсы"] = ("Outgoing: unsaved faxes only", "Väljaminevad: ainult salvestamata faksid"),
            ["Загрузка документов…"] = ("Document loading…", "Dokumentide laadimine…"),
            ["Сообщения в главном окне"] = ("Messages in the main window", "Sõnumid peaaknas"),
            ["Сообщения в новом окне"] = ("Messages in a new window", "Sõnumid uues aknas"),
            ["Сообщения скрыты"] = ("Messages hidden", "Sõnumid peidetud"),
            ["Сначала загружать сообщения"] = ("Load messages first", "Laadi sõnumid esimesena"),
            ["Предпочитать электронную форму при выборе документа"] = ("Prefer the electronic form when selecting a document", "Dokumendi valimisel eelista elektroonilist vormi"),
            ["Показывать панель заметок TIFF"] = ("Show the TIFF annotation toolbar", "Näita TIFF-märkuste tööriistariba"),
            ["Панель заметок TIFF"] = ("TIFF annotation toolbar", "TIFF-märkuste tööriistariba"),
            ["Электронная форма"] = ("Electronic form", "Elektrooniline vorm"),
            ["Отображение связей"] = ("Link display settings", "Seoste kuvamise seaded"),
            ["Отображение связей…"] = ("Link display settings…", "Seoste kuvamise seaded…"),
            ["Порядок документов:"] = ("Document order:", "Dokumentide järjestus:"),
            ["По порядку связи"] = ("By link order", "Seoste järjekorras"),
            ["По дате (по возрастанию)"] = ("By date (ascending)", "Kuupäeva järgi (kasvavalt)"),
            ["По дате (по убыванию)"] = ("By date (descending)", "Kuupäeva järgi (kahanevalt)"),
            ["Группировать по типам при количестве:"] = ("Group by type at document count:", "Rühmita tüübi järgi dokumentide arvust:"),
            ["Порядок типов:"] = ("Type order:", "Tüüpide järjestus:"),
            ["Сначала связанные с эл. формой"] = ("Electronic form links first", "Elektroonilise vormi seosed esmalt"),
            ["По алфавиту"] = ("Alphabetically", "Tähestiku järgi"),
            ["Введите неотрицательное целое количество документов."] = ("Enter a nonnegative whole document count.", "Sisesta dokumentide mittenegatiivne täisarv."),
            ["Профиль не удалось прочитать. Изменения действуют до закрытия окна."] = ("Profile could not be read. Changes last until this window closes.", "Profiili lugemine ebaõnnestus. Muudatused kehtivad akna sulgemiseni."),
            ["Переместить столбец вверх"] = ("Move column up", "Liiguta veerg üles"),
            ["Переместить столбец вниз"] = ("Move column down", "Liiguta veerg alla"),
            ["Сообщения и подтверждения"] = ("Messages and confirmations", "Sõnumid ja kinnitused"),
            ["Задержка автопрочтения, мс (0 — отключено)"] = ("Automatic read delay, ms (0 disables)", "Automaatse lugemise viivitus, ms (0 keelab)"),
            ["Перейти к следующему документу после отправки сообщения"] = ("Go to the next document after sending a message", "Pärast sõnumi saatmist mine järgmisele dokumendile"),
            ["Другие параметры пока недоступны."] = ("Other options are currently unavailable.", "Muud valikud pole praegu saadaval."),
            ["Введите целое число миллисекунд."] = ("Enter a whole number of milliseconds.", "Sisesta millisekundite täisarv."),
            ["Настройки оператора недоступны. Закройте и откройте окно для повторного чтения."] = ("Operator settings unavailable. Close and reopen to reread.", "Operaatori seaded pole saadaval. Uuesti lugemiseks sulge ja ava aken."),
            ["Сохранение не подтверждено. Закройте и откройте окно для повторного чтения."] = ("Save outcome unconfirmed. Close and reopen to reread.", "Salvestamine pole kinnitatud. Uuesti lugemiseks sulge ja ava aken."),
            ["Язык сотрудника недоступен. Проверьте привязку Windows-пользователя."] = ("Employee language unavailable. Check the Windows user mapping.", "Töötaja keel pole saadaval. Kontrolli Windowsi kasutaja seost."),
            ["Не удалось прочитать настройки языка."] = ("Could not read language settings.", "Keele seadete lugemine ebaõnnestus."),
            ["Документ"] = ("Document", "Dokument"), ["Вид"] = ("View", "Vaade"),
            ["Заметки"] = ("Annotations", "Märkused"), ["Настройки"] = ("Settings", "Seaded"),
            ["Перейти…"] = ("Go to…", "Mine…"), ["Отправить…"] = ("Send…", "Saada…"),
            ["Связать…"] = ("Link…", "Seo…"), ["Папка"] = ("Folder", "Kaust"),
            ["Помощь"] = ("Help", "Abi"), ["Справка"] = ("Help", "Abi"),
            ["Язык интерфейса"] = ("Interface language", "Kasutajaliidese keel"),
            ["Язык интерфейса…"] = ("Interface language…", "Kasutajaliidese keel…"),
            ["Отмена"] = ("Cancel", "Tühista"), ["Закрыть"] = ("Close", "Sulge"),
            ["Да"] = ("Yes", "Jah"), ["Нет"] = ("No", "Ei"),
            ["Применить"] = ("Apply", "Rakenda"), ["Сбросить"] = ("Reset", "Lähtesta"),
            ["По умолчанию"] = ("Defaults", "Vaikeseaded"), ["Обновить"] = ("Refresh", "Värskenda"),
            ["Найти…"] = ("Find…", "Otsi…"), ["Найти по коду…"] = ("Find by ID…", "Otsi koodi järgi…"),
            ["Сохранить…"] = ("Save…", "Salvesta…"), ["Свойства…"] = ("Properties…", "Atribuudid…"),
            ["Выход из программы"] = ("Exit", "Välju"), ["Очистить выделение"] = ("Clear selection", "Tühista valik"),
            ["Группировка…"] = ("Grouping…", "Rühmitamine…"), ["Фильтр…"] = ("Filter…", "Filter…"),
            ["Отображать сообщения"] = ("Show messages", "Näita sõnumeid"), ["Страница"] = ("Page", "Lehekülg"),
            ["Предыдущая"] = ("Previous", "Eelmine"), ["Следующая"] = ("Next", "Järgmine"),
            ["Масштаб"] = ("Zoom", "Suurendus"), ["Увеличить масштаб"] = ("Zoom in", "Suurenda"),
            ["Уменьшить масштаб"] = ("Zoom out", "Vähenda"),
            ["Настройка колонок"] = ("Column settings", "Veergude seaded"),
            ["Настройка колонок…"] = ("Column settings…", "Veergude seaded…"),
            ["Сообщения и подтверждения…"] = ("Messages and confirmations…", "Sõnumid ja kinnitused…"),
            ["Списки рассылки…"] = ("Mailing lists…", "Postitusloendid…"),
            ["Правила рабочей папки…"] = ("Work folder rules…", "Töökausta reeglid…"),
            ["Общий доступ к рабочей папке…"] = ("Share work folder…", "Jaga töökausta…"),
            ["Свойства общей папки…"] = ("Shared folder properties…", "Jagatud kausta atribuudid…"),
            ["Отображение сообщений…"] = ("Message placement…", "Sõnumite paigutus…"),
            ["Под каталогом"] = ("Below the catalog", "Kataloogi all"),
            ["Слева от документа"] = ("Left of the document", "Dokumendist vasakul"),
            ["Под документом"] = ("Below the document", "Dokumendi all"),
            ["Назад"] = ("Back", "Tagasi"), ["Показать"] = ("Show", "Näita"),
            ["Колонка"] = ("Column", "Veerg"), ["Ширина"] = ("Width", "Laius"),
            ["Прочитан"] = ("Read", "Loetud"), ["Название"] = ("Title", "Nimetus"),
            ["Тип"] = ("Type", "Tüüp"), ["Номер"] = ("Number", "Number"), ["Дата"] = ("Date", "Kuupäev"),
            ["Сообщение"] = ("Message", "Sõnum"), ["Проведено"] = ("Posted", "Kinnitatud"),
            ["Описание"] = ("Description", "Kirjeldus"), ["Код"] = ("ID", "Kood"),
            ["Исправьте значения ширины."] = ("Correct the width values.", "Parandage laiuse väärtused."),
            ["Оставьте хотя бы одну колонку; ширина должна быть от 35 до 2000."] = ("Keep at least one column; width must be between 35 and 2000.", "Jätke vähemalt üks veerg; laius peab olema 35 kuni 2000."),
            ["Не удалось применить настройки."] = ("Could not apply settings.", "Seadete rakendamine ebaõnnestus."),
            ["Добавить"] = ("Add", "Lisa"), ["Удалить"] = ("Delete", "Kustuta"),
            ["Изменить"] = ("Edit", "Muuda"), ["Выбрать"] = ("Select", "Vali"),
            ["Создать"] = ("Create", "Loo"), ["Печать"] = ("Print", "Prindi"),
            ["Архив документов"] = ("Document archive", "Dokumentide arhiiv"),
            ["Персональные сообщения для одного документа"] = ("Personal messages for a single document", "Isiklikud sõnumid ühe dokumendi jaoks"),
            ["Подтверждать завершение работы"] = ("Confirm ending work", "Kinnita töö lõpetamine"),
            ["Прочитать сообщения при завершении работы"] = ("Read messages when ending work", "Loe sõnumeid töö lõpetamisel"),
            ["Всегда"] = ("Always", "Alati"), ["Никогда"] = ("Never", "Mitte kunagi"), ["Спрашивать"] = ("Ask", "Küsi"),
            ["Автоматически обновлять папки запросов"] = ("Automatically refresh query folders", "Värskenda päringukaustu automaatselt"),
            ["Интервал обновления, минуты"] = ("Refresh interval, minutes", "Värskendusintervall minutites"),
            ["Личные списки рассылки показывать первыми"] = ("Show personal mailing lists first", "Näita isiklikke leviloendeid esimesena"),
            ["Дополнительно"] = ("Additional settings", "Lisaseaded"), ["Дополнительно…"] = ("Additional settings…", "Lisaseaded…"),
            ["Отображение факсов…"] = ("Fax display…", "Fakside kuvamine…"), ["Принтер"] = ("Printer", "Printer"),
            ["Архив документов — тестовые данные"] = ("Document archive — test data", "Dokumentide arhiiv — testiandmed")
        };

    /// <summary>Translates an explicitly identified static UI caption; missing resources retain the source text.</summary>
    public static string Translate(string source, string? language) => Captions.TryGetValue(source, out var value)
        ? language switch { "en" => value.English, "et" => value.Estonian, _ => source }
        : language is "en" or "et" && Legacy.TryGetValue(source,out var translations) && translations.TryGetValue(language,out string? text) ? text : source;
}
