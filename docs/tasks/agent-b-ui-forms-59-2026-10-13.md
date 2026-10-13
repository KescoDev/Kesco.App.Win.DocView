# Уточнение ownership59/2 — обязательно перед продолжением

А получил SQL и per-page rotation. [Физическое разделение](ownership-ui-sql-59-2026-10-13.md) имеет приоритет над разделом ownership ниже: PreviewViewModel/DocumentEditorViewModel, Content/DocumentEditingSession/read Signatures/SQL теперь принадлежат А. Б продолжает все семь UI пунктов, включая B59-05, но передаёт shared-core patches А. WPF остаётся только Б; принять точный focus/rotation handoff А. Пользователь требует0 SQL на любой выбор миниатюры, не добавлять refresh/revalidation из UI handlers. Сохранить имеющиеся локальные изменения, не reset/clean.

---

# Б — UI/FORMS-59

Ветка **codex/agent-b-ui-forms-59-2026-10-13**. База `5ee360ab437feb4842ca4142fa72fcf9b26d2619` из актуального `codex/docview-rewrite`. [Общий план](parallel-ui-sql-59-2026-10-13.md), [разбор лога](../audits/ui-regressions-59-2026-10-13/log-triage.md). Пользователь поручил семь пунктов ниже; закрыть каждый реализацией и проверкой. SQL-оптимизация А будет назначена позже.

## Порядок и ownership

Сначала воспроизведение/фиксация причин B59-05/06, затем исправления, остальные пункты отдельными небольшими commits. Нумерация ниже соответствует запросу пользователя. Не ограничиваться макетами, тестовыми адаптерами или очередным PASS старого fixture.

**В этом этапе Б — единственный владелец перечисленных UI/form/navigation файлов, включая ранее принадлежавшие А.** Разрешены необходимые изменения Presentation.Wpf MainWindow/Content/DocumentEditor/Search/FoundSearch/Controls/Workspace/ElectronicForms, их composition Program, соответствующих Presentation.Core Archive/Search/FoundSearch/Preview/DocumentEditor/ElectronicForms VM, Application Workspace/Acquisition и Infrastructure Acquisition/Preferences для дерева/списков; Browser.* и Infrastructure Browser/ElectronicForms, Application ElectronicForms для поведения форм. Точные shared csproj/resources разрешены по необходимости этих пунктов. Tests/helpers добавлять в собственные task-specific файлы; общие coordination docs изменяет координатор.

Исключение безусловно: protected `src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditingHostService.cs` **не читать/не менять**, только Git metadata. Его blob `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. SQL executor/deadline/schema и signature read optimization в scope не входят; если lazy loading требует нового read contract/provider, дать точный handoff координатору, не занимать будущие SQL файлы А молча. Existing paging ports использовать до изменения SQL.

## B59-01 — постоянная геометрия панели изображения

При переходе между изображениями одного документа панель управления изображением не исчезает и не меняет высоту. Не привязывать её Visibility к временному Frame=null/IsBusy: сохранять image-context и геометрию на время загрузки, недоступные команды временно выключать. Не показывать старую страницу как новую; error/cancel/source switch не оставляют ошибочное состояние.

Сохранить требование: при нулевом/множественном выборе документа правая область скрыта. Для электронной формы действуют её собственные controls. Не резервировать пустой viewer при отсутствии выбранного документа.

Проверка: медленный успех/error/cancel, image→image для TIFF/PDF, быстрые переключения; фиксировать bounding rectangles/высоту панели до/во время/после. Отдельно zero/multiple selection.

## B59-02 — редактирование карандашом

Заменить визуальный checkbox команды редактирования на кнопку с релевантным карандашом в общем стиле CommandIcons. Если состояние toggle нужно, оставить его в поведении/pressed state, но убрать checkbox marker. Tooltip/доступное имя/keyboard invocation, disabled/busy/pressed состояния, нормальные DPI/темы. Не использовать иконку свойств документа. Не обходить dirty/save/cancel lifecycle.

## B59-03 — корень «Сканер», дерево отдельно от файлов

Получить настроенный путь/пути сканирования через существующий механизм. Корневой узел **«Сканер» представляет саму папку сканирования**, без дополнительного дублирующего узла с полным UNC. Для нескольких независимых roots сохранить все настроенные источники с понятными подписями, не терять источник и не добавлять фиктивную пустую ступень.

**Все вложенные каталоги читать и строить заранее, без lazy expansion. Файлы читать только при выборе соответствующего каталога** (включая сам «Сканер»). Не перечислять заранее все файлы во всех каталогах для построения дерева. Операции не блокируют UI, имеют отмену/границы и корректную обработку недоступных UNC/папок и циклов junction/reparse. Watcher обновляет нужный участок, сохраняет selection; недоступность не выдаётся за пустое полное дерево.

Файлы выбранной папки показывать в DataGrid с **точными legacy колонками для файлов вне архива**. Сначала изучить legacy и записать mapping caption→поле→format→sort. Не придумывать поля «номер документа/подписи/прочитано» для файлов. Текущее `MainWindow.ExternalFiles.CreateExternalFileList` ошибочно строит колонки из DocumentSortField — заменить правильной моделью. Проверить существующие ExternalListProfile/ExternalListProfileBinding, не плодить второй механизм.

Сохранить единый визуальный стиль всех grid в одном месте. Новое указание уточняет прежнее требование единого профиля: внешний вид общий, **семантика колонок файлов — по legacy**, архивные поля не переносятся на файловый список. Общие архивные списки по-прежнему согласованы по колонкам/порядку/сортировке. Некорректный ранее сохранённый профиль внешних файлов мигрировать/сбросить адресно, не ломая настройки архивных списков.

## B59-04 — дозагрузка при прокрутке всех списков

Убрать две кнопки постраничного перехода внизу grid. Архив/В работе/результаты поиска/внешние папки/сканер и другие списки документов должны автоматически дозагружать строки у конца списка. Провести инвентаризацию реальных surfaces, включая отдельные окна результатов/picker, чтобы не исправить только основной grid. К справочникам/выбору типов формы это требование автоматически не относится.

Использовать существующие bounded paging/read APIs. Append, а не замена видимых строк; стабильная identity/selection/scroll. Один запрос следующей порции на owner, coalescing ScrollChanged, отмена и generation при смене folder/filter/sort. Поздний результат не попадает в другой список. Без дублей/пропусков на стабильном наборе; конец данных останавливает запросы, ошибка позволяет явное повторение и не создаёт retry storm. Малый список/большой viewport дозаполняется без бесконечного цикла.

UI virtualization включена, но она не считается lazy data loading. Сортировка/фильтр должны соответствовать всему источнику, не только загруженной порции; доказать используемый контракт для файлов и архивных страниц. Для scanner tree не подменять directory-only enumeration полной загрузкой файлов. Локальный wait над загружаемой панелью; другие панели доступны.

Проверка источников с количеством строк больше нескольких порций, быстрая смена папок/сортировки в середине загрузки, error/cancel/end, selection на стыке. Замерить число read requests/порций, исключить дубли и непреднамеренное чтение всех файлов поддерева.

## B59-05 — выбор не отскакивает при быстрых стрелках

Воспроизвести отдельно:
- миниатюры: Down, Down и Up, Up, удержание клавиши, смена направления;
- ListView выбора изображения/формы: Right, Right и Left, Left, включая переход через электронную форму;
- аналогичные быстрые mouse selections и смешанный mouse/keyboard, медленный TIFF/PDF/load/error.

Последний ввод пользователя определяет **requested selection**, завершение старого render/навигации не должно возвращать SelectedItem/фокус назад. Проверить VM requested/committed page, asynchronous SelectVariant, WPF two-way binding, selection reconciliation, BringIntoView, recycling, focus и программные callbacks. Счёт/переход следующей страницы вести от последнего запроса, не от последнего отрисованного Frame. Не лечить Sleep/debounce, отключением клавиатуры, принудительным возвратом focus либо ожиданием каждого render.

Детерминированно переставить порядок завершения операций и проверить конечную selection/кадр, затем targeted actual WPF keyboard/routed-event test. Честно указать способ input, не называть routed events аппаратным вводом. Записать в диагностику request generation, requested/completed/published identity и причину отмены/отклонения без SQL ради логов.

## B59-06 — форма/SignalR остаётся в DocView

Текущий production log: LegacyBrowserHost завершается неожиданно с **0x8013150A** после Loaded; см. triage. До сбоя есть classic SignalR **foreverFrame (clientProtocol2.1)**, about:blank и противоречивые MainFrame flags. Причину исследовать в реальном Legacy COM/browser host, policy, callbacks и exception handling. Не подменять runtime доказательство успешной сборкой или старым ASP.NET Core WebSocket fixture.

Создать контролируемый классический foreverFrame/streaming iframe сценарий после завершения основного документа: hidden iframe/about:blank, долгий ответ, повторные script messages, reconnect, обычные input/buttons параллельно. Основная форма и subprocess сохраняются, контент не заменяется транспортным URL, нет Clear/Dispose из-за вспомогательных navigation/state events.

SignalR устанавливает сама форма после Loaded. Его соединение **не удерживает wait cursor** и не является критерием окончания загрузки страницы. Пустой/служебный frame не равен top-level navigation. Правильно различать main/frame по фактической identity, не по одному URL.

При недостаточном fatal evidence добавить своевременное логирование subprocess exception chain/stack/HResult, COM event/frame identity, lifecycle/cancel source; fatal запись не должна теряться вслед за pipe/process. Использовать собственные local logs и существующий diagnostics transport. Не скрывать ошибку глобальным catch/не делать бесконечный автоматический restart. Crash dump/Windows event при доступности анализировать локально. Реальные токены/URL/данные пользователя не переносить в Git.

Закрытие B59-06 требует установленной причины и целевого regression proof; при отсутствии воспроизведения явно оставить production acceptance UNVERIFIED и передать конкретные дополнительные evidence, не писать «SignalR исправлен» только по упрощённому fixture.

## B59-07 — обычные ссылки в системном браузере

Пользовательские переходы по обычным web-ссылкам из формы открывать **браузером по умолчанию Windows**, без нового окна DocView/LegacyPopupWindow и без замены текущей формы. Покрыть same-window и target=_blank/NewWindow, клавиатурную активацию и корректное разрешение relative URL. Один пользовательский переход — один внешний запуск; исходная форма/SignalR остаются живы.

Разделить обычную ссылку и внутреннюю работу формы: кнопки/postback, javascript actions, fragment navigation, служебные redirects исходной загрузки, iframe/SignalR/XHR не отправлять в системный браузер. Существующий обмен выбора/сохранения/cookie callback не ломать. Не запускать произвольную shell-команду из URL: штатная shell association для ожидаемой web URI, аргументы не склеивать. Если скрипт пользовательской ссылки вызывает window.open, обработать как ссылку, но фоновый streaming frame не открывать снаружи.

Для Legacy и Chromium определить и проверить соответствующий routing контракт; основной стенд использует Legacy. Изменение отменяет прежнее поведение обычных ссылок через встроенные popup окна. Runtime ограничения Chromium указать честно.

## Приёмка/отчёт

Focused Release builds и проверка изменённых сценариев; без Full/soak/повторного мегапрофиля. GUI разрешён именно для B59 и перечисленных регрессий; прежнее no-GUI относится к A58 postmerge. Не открывать реальные production web links для тестов — управляемый loopback fixture/тестовый launcher достаточно, один ручной системный browser smoke на тестовом URL при наличии стенда.

Отчёт `docs/audits/agent-b-ui-forms-59-2026-10-13/report.md` и `report.json`: exact source/helper pin/tree, B59-01..07 statuses, причины, изменения, commands/evidence, legacy mapping, снимки UI, ограничения и remaining findings. Не объявлять все семь закрытыми по сборке. Raw user logs/файлы/токены не коммитить. После отчёта остановиться до review; merge выполняет координатор.

Постоянные требования: protected host untouched, факсы paused, SQL120 только central; base-only thumbnails без штампов/наложенных аннотаций; SingleInstance; X главного окна сворачивает, явный выход из меню/трея; локальный wait. При новой поставке соблюдать актуальный явно утверждённый состав и PUB-COMPOSITION-01 — не возвращать исключённые компоненты и не менять runtime профиль незаметно. No force/reset/clean/rebase, main/legacy/tags не менять, чужую/untracked работу сохранять.
