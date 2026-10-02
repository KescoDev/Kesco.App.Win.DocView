# Изображения команд в WPF

Последнее требование пользователя 02.10.2026: ресурсы из legacy не переносить.
Оно заменяет предыдущую просьбу использовать исходные рисунки; решение DIV-056
записано в [едином реестре](legacy-divergences.md). PNG, manifest и инструменты
извлечения удалены из активного дерева. История прежнего checkpoint остаётся в Git.

## Подключение

`CommandIcons` в Presentation.Wpf задаёт новый небольшой набор векторных иконок
в C#. Кнопки и меню получают обычный `Image`, чей `Source` — `DrawingImage` с
`GeometryDrawing`. Это штатный [механизм WPF Drawing](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/graphics-multimedia/drawing-objects-overview)
и [Image](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/controls/how-to-use-the-image-element).
XAML, шрифты с глифами, сторонние библиотеки и внешние файлы не требуются.

Каталог сопоставляет только известные command IDs; неизвестные команды остаются
текстовыми. Исходные геометрии написаны здесь, не восстановлены из legacy.
Каждый источник создаётся один раз и замораживается через Freeze, включая вложенные
геометрии/перо. Общие immutable ImageSource безопасно переиспользуются; каждый
контрол владеет отдельным Image. Кэш не растёт от пользовательского ввода.
Вектор масштабируется под DPI, viewport фиксирован 16×16 DIP. Неактивная кнопка
приглушает иконку. Декоративный Image не получает focus и не перехватывает мышь.

Кнопки сохраняют captions/tooltips, русские Automation.Name и прежние AutomationId.
Изображения отличаются от legacy; общая компоновка команд сохранена. Нет доступа
к БД/Domain/Application и загрузки старых сборок, RESX или сериализованных объектов.
Для будущих raster-изображений правило AGENTS требует новых проверенных WPF Resource,
фиксированного pack URI, OnLoad/Dispose/Freeze; текущим векторам URI не нужны.

## Проверка

`tools/Test-DocViewUiIcons.ps1` — supervised GUI: видимые Image для 11 команд,
accessible names, Refresh через UIA Invoke, screenshot checkpoint и фактическое
закрытие owned процесса. Действия и весь сценарий имеют конечные deadlines.
Это отдельная проверка изменения изображений, не завершение текущего этапа B02.02.
Проверено 02.10.2026: Release build — 0 ошибок и предупреждений; supervised GUI —
13 проверок PASS, unexpected dialogs = 0. Main-icons checkpoint осмотрен:
TEMP/docview-icons-ui-95c305ee060b41458396e0413e4434a7. Native mouse click в этом
прогоне не проверялся; Refresh вызван UIA Invoke. Старые bitmap/hash результаты
к новой реализации не относятся. Большой DPI и matched legacy screenshot пока
не проверены (B19).
