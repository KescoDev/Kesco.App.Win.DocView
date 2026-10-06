# Визуальная компоновка legacy: источники и актуальная приёмка

> Актуальное уточнение 06.10.2026: для текущего B-UI-01 действуют [SHELL-задание](tasks/agent-b-main-window-legacy-ui.md) и его критерии. Существенные необоснованные отличия панелей и кнопок блокируют приёмку. Functional GUI PASS не доказывает визуальное соответствие; source-only evidence не является runtime-match. DIV-052 сохраняется. Приведённые ниже 80% — исторический ориентир, не критерий закрытия текущего batch.

Историческое уточнение пользователя 02.10.2026: строгого совпадения пока не требуется,
достаточно примерно 80% сходства. Оно заменяет более строгие требования
01.10.2026 и прежние формулировки в документах миграции. Сохраняем узнаваемые
панели, их взаимное положение, группы команд и последовательность действий.
Точные размеры, отступы, шрифты, иконки и оформление контролов не блокируют этап.
80% — пользовательский ориентир, не результат вычисленной метрики.
Функциональные проверки и бизнес-правила этим решением не ослаблены.

Текущие начальные настройки главного окна по отдельному решению пользователя:
развёрнуто на рабочую область монитора, общая левая область дерева/списка — 25%
доступной ширины. Колонки 1:3 масштабируются при изменении размера; разделители
и необязательные сообщения сбоку занимают отдельные полосы. Ручное изменение
ширины разрешено. Исходные размеры в таблице ниже — справочные, не текущий default.
См. DIV-052.
Сценарии сразу проектируются для соответствующего legacy-визуала: области,
расположение команд, последовательность меню/диалогов, мышь и клавиатура.

## Подтверждённая структура главного окна

Эталон: `docView_old`, pin `cda8bc4`. Источники:

- `Kesco.App.Win.DocView/Forms/MainFormDialog.Designer.cs`,
  `MainFormDialog.resx`, `MainFormDialog.ru.resx`;
- `MainFormDialog.cs`: `SetInfoPlace`, `On_ShowMessage`, загрузка/сохранение
  `ShowInMainWindow`, `InfoGridVisible`, `FoldersHeight`, `DocGridHeight`,
  `LeftPanelWidth`, `InfoGridWidth`, `InfoGridHeight`;
- `Kesco.App.Win.DocView/Grids/InfoGrid.cs`: `LoadInfo`, `loader_DoWork`;
- `Kesco.Lib.Win.Document/Controls/DocControl.cs` и `DocControl.resx`.

Исходные размеры ниже взяты из ресурсов, а не из runtime screenshot. WinForms
измеряет пиксели; для сравнения с WPF нужно фиксировать DPI, язык, внешние/клиентские
размеры окна и загруженные пользовательские настройки. Сохранённые splitter values
могут отличаться от defaults — нельзя представлять их как ошибку компоновки.

| Область | Legacy default / состав | Обязательное отношение областей |
| --- | --- | --- |
| Client area | 1016 × 490; основная рабочая область 1016 × 417 | Меню/команды сверху, status bar снизу |
| Основной разделитель | левая панель 309, splitter 8, документ справа 699 | Дерево/список слева от документа |
| Левая панель | дерево 183, splitter 8, нижняя область 226 | Дерево над списком |
| Нижняя левая область | InfoGrid 48, splitter 8, docGrid 170 | В default режиме сообщения между деревом и документами |
| InfoGrid placement 0 | «Под каталогом» | Между folders и docGrid |
| InfoGrid placement 1 | «Слева от документа» | Отдельная вертикальная область справа от дерева/списка, слева от docControl |
| InfoGrid placement 2 | «Под документом» | Под docControl справа |
| InfoGrid visibility | `InfoGridVisible`, команда «Отображать сообщения» | Скрытие освобождает место, сохраняет выбранное размещение |
| DocControl | variantList / signDocumentPanel сверху; conversationTree и image editor; browser/export browser | Состав и collapsed state определяются исходными настройками и типом документа |

InfoGrid содержит сообщения (отправитель/дата, получатели/текст), **не** карточку
реквизитов документа. Нельзя «восстановить» legacy, переместив новую metadata card
на место InfoGrid. `DocControl` также не равен придуманным вкладкам
«Изображение / Реквизиты»: его состав нужно переносить по собственным исходникам.

Порядок верхнего меню в Designer: «Документ», «Вид», «Заметки», «Настройки»,
«Перейти…», «Отправить…», затем `menuNewLink`, `menuItem4`, «?».
Названия последних двух и их runtime availability надо брать из соответствующих
ресурсов/инициализации, не придумывать. «Страница» и «Масштаб» — вложенные группы.

## Порядок реализации и проверки для каждой формы

1. Указать legacy class/Designer/resx и весь код runtime размещения/видимости.
2. Зафиксировать карту областей, размеров/пропорций, команд, колонок, начального
   состояния, splitter settings и доступности; получить runtime baseline, когда
   эталон можно запустить с эквивалентными данными/настройками.
3. Построить эту композицию в C# WPF с MVC и ленивыми виртуализированными
   областями. Заменять техническую реализацию контроля, сохраняя его место и смысл.
4. Написать сценарий для этой композиции: semantic selectors соответствующих
   контролов, корректные меню/диалоги, ожидаемые состояния и screenshot checkpoints.
   Проверять положение/порядок/видимость областей, а не только результаты команд.
5. Запускать под независимым supervisor, ограничить отдельные действия и общий
   сценарий. Необработанное состояние/открытое меню — FAIL по deadline с последним
   действием, короткой диагностикой и очисткой только собственных процессов.
6. Отдельно записать functional result и визуальную оценку. Для текущего уровня
   достаточно сопоставления source layout с просмотренными GUI checkpoints;
   отсутствие matched runtime baseline само по себе не блокирует этап.
   Не заявлять точное совпадение либо измеренный процент. Оставшиеся отличия
   фиксировать отдельно для B19; существенную потерю областей/команд не скрывать
   за допустимыми косметическими различиями.

## Исходная карта окна поиска B08

`XmlSearchForm` наследует `Kesco.Lib.Win.Document.Search.SearchOptionsDialog`;
изучать только производный класс недостаточно. Layout и captions находятся в
`Kesco.Lib.Win.Document/Search/SearchOptionsDialog.cs` и одноимённых resx.
В default ресурсах client area 560 × 446; сверху tab групп критериев, ниже
`lv` доступных условий, splitter, затем `searchHTMLRepresentation` текущего
запроса. Внизу — checkbox «в найденных» / «добавить к найденным» и панель
Clear/Search/Save/SaveAs/Cancel. Runtime `TabHeightResize` сокращает tab до
высоты заголовков; `EnabledFeatures` задаёт видимость нижних команд, а layout
настройки сохраняют высоту списка. Поэтому ресурсные 72 px tab не являются
неизменной runtime высотой.

Это не окно с четырьмя новыми вкладками ID/criteria/XML/saved и нижним results
grid. До исправления View требуется изучить group mapping `tab_init`, обработку
выбора/редактирования условия и исходные editor dialogs. После поиска
`XmlSearchForm.StartClosed` обновляет Found и закрывает поиск; новую async
реализацию следует связать с соответствующим Found-контекстом основного окна,
сохраняя approved XML review/repair/confirmation правила. Старые технические
WindowsWait/потоки/Invoke не переносить.

## Текущие ограничения и работа по плану

Современный MainWindow переведён на исходный общий tree/InfoGrid/DocGrid слева,
document surface справа, один menu/toolbar сверху и status bar снизу. Новые
metadata/image tabs удалены; все placements 0/1/2 сообщений реализованы.
Исходные menus/default proportions взяты из Designer/resx. Это **не подтверждённая
идентичная компоновка**: DocControl variant/signature/conversation sections,
исходные иконки и runtime comparison ещё открыты. B01/B02/B06 functional stand evidence сохраняет силу
только для проверенных действий; требуются исправления View и повторная GUI
приёмка с контролем структуры. До реализации надо уточнить соответствующие
детализированные задания, не смешивать перенос логики со случайным редизайном.

B08 `FoundSearchWindow` объединяет новые tabs/editor/results; завершённые tests
и simulator GUI подтверждают функциональные сценарии, но не точное соответствие
legacy Search/Query/Found workflow. Требуется сопоставление legacy-форм и перенос
этого workflow в правильную визуальную композицию до окончательной приёмки B08.

B09 каталог должен использовать соответствующий корень/ветки существующего
дерева и общие панели главного окна. Новая отдельная вкладка «Каталог» поверх
целого рабочего окна не является утверждённой legacy-компоновкой.

Скриншоты и transient отчёты остаются в TEMP; не включать их в Git автоматически.
Runtime baseline и попиксельное сравнение на данном шаге **не выполнены**.

Ранее `query session` показал RDP-сеанс Nick в состоянии `Disc`; затем сеанс
стал Active, позднее снова Disc. B09 supervised source-layout сценарий теперь
пройден: shared tree/DocGrid, source Links popup, grouping/date и owner/child exit.
Непустые PNG checkpoints просмотрены; см. [catalog validation](features/catalog-validation.md).
Это ещё не matched legacy baseline и не проверка native mouse/keyboard. При Disc PrintWindow может
возвращать чёрное содержимое при доступном UIA tree. Это не валидный screenshot
checkpoint и не доказательство соответствия legacy. Визуальные сравнения и
mouse/keyboard сценарии повторить в подключённом незаблокированном сеансе;
не обходить ограничение изменением пользовательской сессии без полномочий.

Исходные каталожные диалоги: PropertiesCurrentPersonDialog client 178×72,
SettingsGroupOrderDialog 234×175, SettingsDateFiltersDialog 314×187; координаты
контролов перенесены в C# WPF. Общий LookupWindow пока требует form-specific
сопоставления. Source InfoStyle: employees 80 px + stretched date/message,
подчёркнутый sender/date header и recipients/body rows. В audited
InfoGrid.loader_DoWork oldSender/oldSent не обновляются: фактически каждый message
получает отдельный header, между ними пустая строка. Не считать задуманное grouping
подтверждённым поведением. MessagePane сохраняет отдельные headers и разделитель;
image-time-dependent colors и runtime сравнение остаются открыты.

B09 document-type picker перенесён по фактическому call path:
ТипДокументаSearchForm selected list → SelectTypeDialog filter/three sections.
Скрытый parent возвращается после actual child close; cancelled draft не пишет
XML. Fixed picker client 538×471, selected-list client 410×151, ru resources,
исходные default flags/chrome и virtualized lists перенесены. Source map и
remaining form assignments: [catalog-lookup-layouts.md](features/catalog-lookup-layouts.md).
Supervised Test-DocViewTypeLookup прошёл пять checks, PNG просмотрены.
Это source-based composition evidence; полная визуальная приёмка не заявляется
без equivalent-state/DPI legacy runtime screenshots. B08 outer search/editor
layout также остаётся отдельным незакрытым gap.

B10 content surface теперь C#-only: полоса image/printed/data вариантов над
page toolbar, recycled thumbnail lane слева от изображения, Chromium вместо
image region при electronic selection. Main navigation/list сохраняет 25%.
Standalone DocumentWindow повторно использует surface и независимый viewport;
полная source InfoGrid child composition и nested picker shared surface ещё
в работе. Source-based map реализован частично; новые runtime screenshots/GUI
этого этапа не выполнялись, visual acceptance не заявляется.
