# Изображения команд в WPF

Уточнение пользователя 02.10.2026: **сохранить рисунки, убрать legacy-механизмы
ресурсов**. Используем WPF Image/ImageSource, не RESX, WinForms ImageList или
старые ресурсные сборки. Решение DIV-056 — в [едином реестре](legacy-divergences.md).
Векторные замены сняты.

## Подключение и владение

Оригинальные PNG находятся в `Assets/Icons` в WPF-проекте (26 общих и 14 рисунков редактора).
В csproj они включены как `Resource`, а не `EmbeddedResource`/Content.
`CommandIcons` сопоставляет известные command AutomationIds с фиксированными
именами. Каждый контрол получает собственный Image; его Source — общий immutable
BitmapSource из pack URI `/DocView.Presentation.Wpf;component/Assets/Icons/...`.
Неизвестная команда сохраняет текст. Это штатный механизм
[WPF pack URI](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/app-development/pack-uris-in-wpf)
и [Image](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/controls/how-to-use-the-image-element),
использованный из C# без XAML.

OnLoad полностью декодирует маленький PNG до закрытия stream; loader проверяет
размер до 64 KiB, единственную frame и 16×16 pixels (исходный fragment — 17×17,
стрелка multiple selection — 11×13). BitmapSource заморожен Freeze;
источники можно разделять между контролами. Кэш ограничен набором packaged файлов;
пользовательские paths, URI и данные не участвуют. Loader вызывается при создании
WPF UI на Dispatcher. Нет старых DLL, десериализации объектов или сетевых запросов.

Рисунки и alpha сохранены без изменений. Размер 16 DIP и NearestNeighbor сохраняют
читаемость исходного pixel artwork. Disabled иконки приглушаются; Image не получает
focus и не перехватывает input. Кнопки сохраняют captions/tooltips, русские
Automation.Name, прежние AutomationId и команды.

## Происхождение

`Assets/Icons/manifest.json` содержит справочные исходные пути/индексы и SHA256 PNG,
baseline `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`. Это provenance, не runtime
resource container. Команды MainFormDialog проверены по Designer Tag/ImageIndex:
Search 15, Refresh 1, Grouping 22, Filter 24, Messages 42, Send 14, Links 31,
GotoWork 18, GotoCatalog 17, Previous/Next 9/10, Zoom 2/3, Rotate 7.
Undo/Redo — отдельные оригинальные рисунки. PNG восстановлены из уже проверенного
локального checkpoint `97bcaec`; старые resource containers и extraction tools
в активное дерево не возвращаются. Неиспользуемые PNG не поставляются.

Для B12 Stamp/DSP добавлены исходные indices46/47 (`MainFormDialog.Designer.cs:
1859/1866`). Два PNG также восстановлены непосредственно из checkpoint `97bcaec`;
перед записью проверены bounded blob size, PNG header,16×16 и исходные manifest
SHA256. Runtime получает только обычные WPF Image resources; ни старые контейнеры,
ни инструменты десериализации не возвращаются. Их новый GUI acceptance входит B12.

## Проверка

Проверены SHA256 всех 24 PNG — исходные байты сохранены.
`tools/Test-DocViewUiIcons.ps1` — supervised GUI: 11 toolbar Image/accessible names,
Refresh через UIA Invoke, screenshot checkpoint и фактический выход owned процесса.
Каждое действие и весь сценарий ограничены deadline. Это проверка картинок, не
завершение текущего B02.02. После восстановления PNG Release build прошёл без
ошибок/предупреждений; GUI — 13 PASS, unexpected dialogs = 0. Checkpoint осмотрен:
TEMP/docview-icons-ui-8be3655b644b41609d3089c2c9a59069. Refresh проверен UIA Invoke,
native mouse click в этом прогоне не проверялся.
Большой DPI и matched legacy screenshot пока не проверены (B19).

## Компактная панель DocumentImageEditor

Добавлены 14 оригинальных рисунков из Resources/Images редактора; несмотря на
суффикс .bmp исходные файлы уже содержат PNG. В Assets/Icons сохранены исходные
байты без конверсии/масштабирования, checked signature/size/hash; отдельный
editor-manifest.json фиксирует submodule commit, исходные имена и SHA-256.
Runtime по-прежнему не использует RESX/legacy assemblies. Единственное явно
разрешённые исключения размеров — editor-fragment.png 17×17 и editor-dropdown.png
11×13 из ImageDropDownArrow.bmp; остальные 16×16.
Иконки показываются в исходном размере DIP с общими frozen источниками.
