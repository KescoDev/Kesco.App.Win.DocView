# Исходные иконки команд в WPF

Требование пользователя 02.10.2026: подключать корректно и безопасно исходные
иконки к WPF-кнопкам. Ресурсы находятся в `src/DocView.Presentation.Wpf/Assets/Legacy`;
`manifest.json` содержит исходные пути, baseline commit, индексы и SHA256 PNG.

## Источник и перенос

Baseline `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`.
`Forms/MainFormDialog.resx:toolbarImageList.ImageStream` содержит 48 изображений
16×16. Индексы команд проверены по соответствующим `.ImageIndex` и Designer Tag:
Search 15, Refresh 1, Grouping 22, Filter 24, Messages 42, SendMessage 14, Links 31,
GotoWork 18, GotoCatalog 17, Previous/Next 9/10, ZoomIn/Out 2/3, RotateCW 7.
`gotoFoloderButton` несмотря на имя имеет Tag `GotoCatalog`; это архивная команда,
а не подключение папки на диске. Undo/Redo берутся из отдельного app Resources.
Файлы ImageUndo.bmp/ImageRedo.bmp фактически PNG RGBA; проверена сигнатура,
в новый ресурс копируются байты без преобразования или изменения alpha.

`tools/Import-DocViewLegacyIcons.ps1` — офлайн-инструмент для этого baseline.
Проверяет commit и известные source hashes, запрещает DTD/внешние XML entities,
ограничивает размер. `LegacyIconPixels.cs` читает только фиксированную literal
оболочку и единственный byte[]; неизвестные формы записей отклоняет. Это не
общий NRBF reader и не deserializer. Никакие типы из метаданных не создаются.
RLE ограничен 1 MiB; проверяются palette/mask dimensions, offsets и длина.
Прозрачность берётся из отдельной 1-bit маски ImageList. Выход — обычные PNG.
Не запускаются WinForms/GDI/COM, BinaryFormatter, ResourceReader или старые DLL.
Современное безопасное чтение NRBF также описано в
[Microsoft migration guide](https://learn.microsoft.com/en-us/dotnet/standard/serialization/binaryformatter-migration-guide/read-nrbf-payloads);
здесь применяется ещё более узкий формат именно проверенного ресурса.

## Runtime

PNG включены как WPF Resource в проект. LegacyUiIcons сопоставляет command IDs
с фиксированными именами ресурсов; никаких пользовательских путей/URI. OnLoad
закрывает stream после decode, проверяет единственную 16×16 frame и Freeze.
Кэш ограничен фиксированным набором; каждый button/menu получает новый Image,
а не уже прикреплённый visual. MainWindow toolbar заменяет текстовые Unicode
значки оригинальными иконками; preview/pager и соответствующее menu используют
те же bitmap sources. Неизвестные/ещё не сопоставленные команды сохраняют текст.
Поиск по коду и paging повторно используют соответствующие search/navigation
иконки; это не заявление об отдельной идентичной legacy кнопке.

Декоративные Image не захватывают focus или input. У кнопок остаются явные
Automation.Name, прежние AutomationId, captions/tooltips и команды. Исходный
16×16 рисунок сохраняет логический размер; DPI масштабируется WPF. Отдельно
проверить appearance на большом DPI в финальной B19 фазе. Новая лицензия или
внешний пакет не добавлены; ресурсы принадлежат существующим исходникам проекта.

Test-DocViewLegacyIcons: **50 PNG/hash/dimension checks PASS**, все 50 содержат
прозрачные пиксели; **6 malformed envelopes отклонены**. Release: 0 warnings/errors.
Test-DocViewUiIcons: **13 checks PASS**, 11 видимых toolbar icons/accessible names,
semantic Refresh и actual owner exit. Unexpected dialogs = 0. Осмотрен main-icons
checkpoint; TEMP/docview-icons-ui-0b95cac66ea242cabae9cbf82b10ce30.
Первый cold startup превысил deadline, следующий прогон остановился при отказе
Windows предоставить foreground для native click; ввод не был отправлен, owned
process очищен. Успешный вариант использует UIA Invoke; native click не заявлен
проверенным. Disabled icons имеют сниженный opacity; normal pixels не изменяются.
Это не measured visual percentage и не завершение логики B02.02.
