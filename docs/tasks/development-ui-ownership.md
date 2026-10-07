# Текущее владение — revision 13

Б: MERGE-VAL-03, read/build/test exact merge e83cb9abffdc8103ef4ddd39bf558238281129d5; reporting docs и адресные validation-only предложения в codex/agent-b-merge-fixes. А: WAIT, source/стенд не менять. Source/Guard merge заморожен до review. [Задание](post-merge-guard-validation-2026-10-07.md).

Это заменяет все несовместимые historical active/wait/validation-owner указания ниже. Guard priority 438ee53. После принятой проверки: Б B13–B14, А B15–B18, единые пакеты в новых ветках от одной базы; контракты и ownership уточняет координатор до старта.

# Основная разработка и визуальное соответствие legacy — 06.10.2026

Прямое поручение пользователя: А ведёт основную разработку, включая весь новый функционал и его UI. Б в отдельной ветке приводит **уже законченные** формы и окна к визуальному макету legacy. Б не разрабатывает недостающие функции.

## База и ветки
- Объединённый исходный checkpoint: `0e0ffd32f6b63f23e505dedcd62bccdb3afbdf64`; compiled code: `cc34d2d06d0cb3d44d2f4a8a698b60baafcb0d61`; финальный GUI tool: `97ad3bdc17c272b9ae0d2f994c3a3ed364e717e1`.
- А: `codex/agent-a-development`; Б: `codex/agent-b-legacy-ui`. Обе новые ветки создаются от одного coordination commit поверх checkpoint, без изменения production-кода.
- Интеграционная ветка: `codex/docview-rewrite`. Исполнители публикуют обычные commits/push только в назначенную новую ветку; интеграция остаётся у координатора.
- Старые ветки временно сохранены. Browser checkpoint `0d9bd4b259e97d63157d6a9cf993dbd5c0b3847d` и review `7830f87ce5750f0c003acb5b8271d9dd391f4492` доступны в старой B-ветке, не входят в проверенную production-базу, не активированы. Не удалять их до сохранения всей истории в согласованном архивном ref/ancestry.
- Перед переходом проверить status/log и сохранить local/untracked work. У А отмечен untracked root DocumentEditingHostService.cs: не удалять/не добавлять автоматически. Предпочесть отдельный чистый worktree от новой remote branch. Не reset/clean/stash/rebase/force. Исходники legacy только читать.

## Разделение
| Область | Владелец |
| --- | --- |
| Domain/Application/Infrastructure/Persistence, runtime, интеграции, бизнес-правила | А |
| Новые окна, новые контролы/действия/состояния, завершение незаконченного UI, ViewModels | А |
| Внешний вид завершённых форм, перечисленных в active whitelist | Б |
| Общие ресурсы/контролы, startup, проекты, пакеты, общие тестовые инструменты | А; Б только предлагает точечное изменение |
| Единые progress/DIV/feature contracts | А |
| Задания, START-HERE, coordination-state, выдача UI batch и review | Координатор |

Историческое владение Б семью roots B14 и browser-research отменено для новых задач: поддержка этих компонентов теперь у А, **но named production gates остаются закрыты до отдельного задания**. Текущий A slice — B13, не B14 activation. Browser replacement/runtime repackaging не назначены.

## Передача законченной формы
1. А заканчивает логику и работоспособный UI, тестирует и публикует handoff с exact SHA, сценариями и перечнем view/resource файлов.
2. Координатор проверяет результат и публикует READY_FOR_VISUAL с exact SHA/whitelist. На этот batch файлы резервируются за Б.
3. Б проверяет соответствие формы переданному состоянию; меняет только визуал, подтверждает сравнение и сохранение поведения.
4. Координатор принимает визуал и интегрирует; лишь затем reservation снимается. Новая функциональная доработка этого же окна возвращает его А и требует нового handoff.
Одновременные правки одного файла/общего стиля запрещены даже в разных ветках. При срочной функциональной ошибке Б пишет точный blocker и продолжает другую готовую форму; не чинит логику. А не меняет reserved файлы до передачи координатором.

## Первое назначение
- А: [A-DEV-01: B13 часть и остаток](agent-a-main-development.md).
- Б: [B-UI-01: готовые формы legacy](agent-b-legacy-ui-parity.md).
- [Точный initial whitelist Б](ui-parity-initial-whitelist.json) — резервируются только эти файлы, и только визуальные выражения/компоновка. Файл с кодом обработчиков не разрешает Б менять обработчики.
- Остальные окна входят в общий inventory Б как A_OWNED/WAITING_COMPLETION до отдельной передачи; отсутствие их в первом batch не исключает их из общей цели **всех форм и окон**.
- GUI на одном интерактивном desktop и SQL-fixture прогоны одного стенда выполнять последовательно. Не трогать чужие процессы. Если stand занят — продолжать исходники/сравнение, не конкурировать за ввод.

## Приёмка
Сначала аудит handoff/diff/evidence, затем исправления либо следующая задача. Нет подтверждений — BLOCKED, не PASS. Runtime-отчёт исполнителя отделять от независимого source review. Новая функция без своей GUI-проверки не передаётся Б; визуальный batch без реально просмотренных сопоставлений не принимается. Общий target legacy-композиции — все существующие завершённые окна, а не только shell и не произвольная квота «80%».
Сохранять принятые DIV, MVVM, C# WPF, асинхронное владение и безопасность. Не возвращать ошибочное legacy-поведение ради внешнего вида.

## Уточнение 06.10.2026 — главное окно в приоритете Б

По подтверждённому поручению пользователя текущий B-UI-01 расширен [B-UI-01-SHELL](agent-b-main-window-legacy-ui.md). Это не приёмка уже сделанных диалогов и не новый функциональный этап.
Б сохраняет и публикует их checkpoint, затем приоритетно исправляет готовую визуальную композицию главного окна и его существующие меню/кнопки. [Объединённый whitelist](ui-parity-initial-whitelist.json) теперь включает 40 view files: прежние 36 и четыре MainWindow-файла; [baseline blobs](ui-parity-main-window-baseline.json).
А не меняет эти четыре файла до review/возврата координатором. Остальные MainWindow partials, общие ресурсы/CommandIcons, функции и новые окна остаются у А. Для недостающего поведения Б записывает конкретный запрос, не делает fake-элементы.
Это точечное исключение из прежнего общего запрета Б на MainWindow, только в перечисленных файлах и только для визуала. Приоритет этой записи и SHELL-задания выше исторического списка исключений в тексте B-UI-01; JSON обновлён согласованно.
Существенные необоснованные отличия панелей/кнопок блокируют приёмку; functional GUI PASS и «80%» её не заменяют. Нет matched legacy runtime — SOURCE_REFERENCE_ONLY, не полная визуальная приёмка. DIV-052 (maximized, 25/75, ручные настройки) сохраняется.

## Уточнение пользователя 06.10.2026, 20:47 МСК — крупные этапы и соразмерные проверки

Пользователь указал, что слишком атомарные задания приводят к преобладанию тестирования над разработкой. Координатор обязан выдавать А законченный пользовательский сценарий или связный набор функций вместе с необходимым UI, а не отдельные primitives/методы/малые wiring-изменения с повторным полным циклом приёмки. Размер этапа определяется полезным результатом и объёмом реализации; формальная оценка «6–8 часов» за счёт тестов не делает задачу крупной.

- Внутри согласованного этапа А последовательно завершает связанную логику и UI без ожидания отдельного задания после каждого подшага. Промежуточные commits допустимы; единый итоговый handoff и review — на весь этап.
- В процессе разработки выполнять сборку и точечные проверки изменённого поведения. Новые проверки покрывают реальные бизнес-риски и подтверждённые дефекты; не дублировать реализацию и один сценарий на каждом уровне.
- Основной набор автоматических проверок и GUI готовить/выполнять после завершения логики и UI всего этапа. Полный unfiltered suite, если требуется заданием, — один итоговый прогон на этап, не на подшаг или каждый commit.
- GUI проверяет пользовательские переходы, wiring, окна и lifecycle. Комбинаторику прав, состояний и ошибок преимущественно проверять более дешёвыми unit/contract/integration tests. Для local/UNC сохранять доказательства важных отличий backend, не размножать весь декартов набор состояний в GUI.
- После исправления запускать regression дефекта и связанные проверки. Повтор полного suite/GUI-матрицы — только при конкретном влиянии на общие контракты, широком integration risk или явно применимом обязательном gate; коротко назвать причину. Ошибка одного сценария не требует автоматического перезапуска всех остальных.
- После docs-only/report/coordination commits не повторять успешные runtime-прогоны. Указать tested source SHA и доказать, что исполняемый код и инструменты не изменены. Для локальной правки инструмента повторять только затронутые сценарии.
- Не добавлять тесты ради количества и не повторять flaky runs до зелёного результата. Сохранить первый failure, проверить гипотезу, отделить дефект приложения от стенда. Продолжать независимую разработку в разрешённых границах.
- Исправления review по возможности объединять в один correction batch; локальный дефект не должен автоматически порождать новый полный этап проверки. Критические дефекты сохранности данных/прав/восстановления исправляются до приёмки.
- В одном итоговом отчёте кратко указать объём реализованных функций, проверки и фактические затраты времени на разработку/тестирование, если они известны; не выдумывать время и не создавать отдельную систему отчётности.

Это правило действует уже для текущего A-DEV-02 и следующих заданий. Не перезапускать ранее успешно завершённые проверки только из-за получения этого уточнения. Новая инструкция меняет масштаб и частоту проверок, но не закрывает findings и не разрешает принять непроверенный код. Ownership Б, сохранность данных, конечные GUI supervisors, DB/native/B14/browser gates сохраняются.

## Уточнение пользователя 06.10.2026, 20:49 МСК — скриншоты Б не включать в основную ветку

Скриншоты и созданные Б изображения визуальной проверки — review evidence, не поставочные ресурсы. При будущей интеграции не включать их в итоговое дерево `codex/docview-rewrite` и `main`, в том числе внутри ZIP, PDF, HTML/base64 или иных контейнеров evidence. Реальные иконки/изображения интерфейса приложения автоматически под этот запрет не подпадают: отличать продуктовые assets от снимков проверки по назначению.

До приёмки Б сохраняет доступные координатору безопасные synthetic evidence в своей ветке/согласованном хранилище и даёт exact commit/path в manifest. Наличие изображений для review остаётся обязательным там, где оно требовалось; запрет включения в основную ветку не отменяет визуальную проверку.

Координатор перед merge перечисляет фактические evidence-файлы по diff и manifest, исключает их из подготавливаемого результата интеграции и проверяет итоговое дерево ДО публикации merge-коммита. Не выполнять сначала обычный merge с картинками и последующий cleanup-коммит. Код, текстовые review/manifest/хеши и отчёты допускаются; ссылки на исключённые картинки должны вести на сохранённый исходный commit/path, а не становиться неработающими относительными ссылками. Не удалять ветку/единственную копию evidence до сохранения необходимых материалов приёмки.

Этот запрет касается итогового дерева веток. Merge с сохранением истории может оставить ранее закоммиченные изображения доступными через родительские коммиты; это не очистка истории и не гарантия уменьшения Git object storage. Переписывать опубликованную историю/force-push для удаления старых объектов этим указанием не поручено. Текущим уточнением merge не выполняется.

## Активная передача после review A-DEV-02 / B-UI-01-C, 06.10.2026

Эта запись и revision 3 whitelist имеют приоритет над прежним резервом 40 файлов и SHELL priority Б.
А получает A-DEV-03: законченный главный workspace (панели/просмотр/сообщения/настройки/команды), включая необходимые функциональные исправления S01–S05/F06. Б получает B-UI-02: готовые свойства/права/связи и завершение диалогов.

Четыре MainWindow files возвращаются А: `src/DocView.Presentation.Wpf/MainWindow/MainWindow.cs`, `src/DocView.Presentation.Wpf/MainWindow/MainWindow.Layout.cs`, `src/DocView.Presentation.Wpf/MainWindow/MainWindow.Display.cs`, `src/DocView.Presentation.Wpf/MainWindow/MainWindow.DocumentMenu.cs`. Б их замораживает и больше не изменяет. Координатор переносит в A-ветку exact B blobs из `3d24fb9f1e56c2707dbb582a4b1ff80fd4068841` вместе с необходимым `src/DocView.Presentation.Wpf/Controls/LegacyParityVisuals.cs`; это узкая передача рабочей основы для доработки, не приёмка всего shell и не merge веток/production. Screenshot evidence не переносится. Exact blobs записаны в `docs/tasks/shell-metadata-transfer-2026-10-06.json`. Shared helper не изменяют оба агента; Б может использовать его без правки, А не меняет семантику, влияющую на диалоги Б.

За Б резервируются 42 view files: прежние 36 без MainWindow плюс шесть metadata views по обновлённому `ui-parity-initial-whitelist.json`. Шесть файлов сверены: одинаковые Git blobs в общей принятой development-базе `0e0ffd32`, текущих A и B. Передаются только существующие законченные состояния: свойства/read/edit с имеющимися guards, предупреждения, права readonly, связи/роль и выбор похожего документа. Это не передача реализации merge, native save, новых полей/команд или неподключённых функций.
А не изменяет эти 42 view files, включая metadata, до нового явного возврата. Не менять публичный контракт их ViewModels/commands ради shell без согласованной передачи; функциональный запрос записать, продолжить независимую часть.
Б не редактирует MainWindow/Content/Messages/DocumentEditor/Core/общие resources и не активирует unavailable действия. Никакие прежние blocked состояния не объявляются готовыми по одному включению пути в whitelist.

A-DEV-02 принят как standalone development slice по source review и reported runtime; BUI-R01/R03 и доставка evidence закрыты, но весь B-UI-01/shell и runtime legacy parity не приняты. Просмотрена выборка 16 PNG; это не проверка всех 73. Остаточные замечания и ограничения см. новые review.
Укрупнение этапов и экономный режим проверки 20:47, исключение скриншотов из интеграции 20:49 обязательны. Старые задания/START не отменяют эту запись. Полноценный merge A/B в integration сейчас не выполняется.

## Текущая передача A-DEV-04 / B-UI-03, 06.10.2026

Эта запись и revision4 whitelist заменяют предыдущий активный резерв42/возврат shell А.
A-DEV-03 принят как development checkpoint по исходникам, Windows/SQL/GUI — отчёт исполнителя. B-UI-02 принят только в проверенном визуальном объёме:14/57 PNG просмотрены, full legacy parity остаётся открытой.
А получает один связный этап supported stand edit/save/delete: `agent-a-image-workflow-completion.md`. Б получает завершённый workspace visual: `agent-b-completed-workspace-legacy-ui.md`.
12 exact A product blobs передаются в B по `workspace-visual-transfer-2026-10-06.json`; 9 старых B blobs совпали с базой A-DEV-03, 3 пути отсутствовали. Это не product merge в integration; screenshot evidence не переносится.
Б резервирует49 Views: прежние42 + `src/DocView.Presentation.Wpf/MainWindow/MainWindow.cs`, `src/DocView.Presentation.Wpf/MainWindow/MainWindow.Layout.cs`, `src/DocView.Presentation.Wpf/MainWindow/MainWindow.Display.cs`, `src/DocView.Presentation.Wpf/MainWindow/MainWindow.DocumentMenu.cs`, `src/DocView.Presentation.Wpf/Content/DocumentContentSurface.cs`, `src/DocView.Presentation.Wpf/Messages/MessagePane.cs`, `src/DocView.Presentation.Wpf/Signatures/DocumentSignaturesPane.cs`.
В этих mixed Views Б меняет только визуальные выражения завершённых состояний, не handlers/model bindings/availability/visibility semantics/async/lifecycle/startup/splitter/capture/persist. Шесть support paths manifest плюс LegacyParityVisuals immutable для обоих. А не меняет49 Views и переданные публичные contracts в своём stand-этапе. Новый функционал всегда у А; exact shared change требует отдельной передачи.
S04/F06/cold-read и BUI-M01 остаются owner backlog; legacy runtime/high-DPI gates открыты. Сохранять default maximized25/75/manual intent и safety minima. Соразмерные проверки и исключение скриншотов из integration/main обязательны. До следующего review не расширять ownership самостоятельно.

## Review B-UI-03 и публикации А, 06.10.2026

[Новый review](../audits/agent-b-workspace-review-2026-10-06.md): Б принят только по scoped visual improvements (12/42 PNG просмотрены), full workspace parity OPEN. А остаётся на A-DEV-04: remote df4efbd пока без новых commits/handoff. W01/W02/W03/W05/M01 добавлены как связный queued composition/display-contract backlog, не новое активное задание.49 Views и frozen support не передаются этим review. Б сохраняет результат и ждёт новой готовой передачи без повторных тестов. Перед будущей доработкой А обязательны explicit ownership release и exact transfer принятых B blobs62d0aed, чтобы их не перезаписать. Integration product этим docs-only обновлением не меняется.

## Активный пакет по просьбе пользователя 06.10.2026 23:55 МСК — около8 часов каждому

Эта запись/revision5 заменяет прежние49-view reservation и ожидание Б после B-UI-03. [Правила пакета](desktop-night-coordination-2026-10-06.md), [А A-DEV-05](agent-a-desktop-completion-8h.md), [Б B-UI-04](agent-b-completed-dialogs-8h.md).
А завершает оставшийся A-DEV-04 и затем без отдельного ожидания выполняет workspace composition/display contracts W01/W02/W03/W04/W05/M01. Это новое поручение, не приёмка отсутствующего04 результата. Ему возвращены13 workspace/metadata Views с exact B blobs из9df9920 по manifest desktop-night-transfer-2026-10-06.json;9 отличаются от A-базы,4 равны. Б больше их не меняет. Ещё5 readiness-unconfirmed paths (FoundSearch2/Lookup/QueryReview/SharedMembership) выведены из B whitelist и возвращены А без нового product copy.
Б резервирует31 готовый Catalog/Folders/Search View по exact JSON; разрешён visual-only существующих embedded popup/context menus внутри этих файлов и optional B-only CompletedDialogVisuals helper. Б не расширяет функциональность и не меняет API. А сохраняет эти31 View и влияющие на них public contracts. Остальные workspace Core/startup/splitter supports доступны А, но LegacyParityVisuals и CommandIcons по-прежнему immutable обоим. Frozen shared/global resources и общие supervisors не менять.
А инструменты image-workflow/** и workspace-composition/**; Б ui-parity/**. Ветки сохраняются.8 часов — ориентир реализации, не искусственное ожидание/тестовые reruns. GUI/SQL fixture последовательно через общий exclusive lease. Screenshots не переносить в A/integration/main; product merge не выполняется.


## Revision 6 — review B-UI-04, 07.10.2026

B-UI-04 product `651c11c597447a40b71d83008df420515fe89bf0` и 64 PNG evidence
прошли coordinator source/visual review в 96-DPI SOURCE_REFERENCE_ONLY scope.
Девять visual diff в exact31 приняты как локальные visual expressions; product
integration не выполнена.

`src/DocView.Presentation.Wpf/Search/SearchDocumentPickerWindow.cs` теперь
**FROZEN_PENDING_EXACT_TRANSFER_TO_A**. Б не меняет его больше; А не меняет до
отдельной безопасной передачи принятого B blob. Причина — baseline lifecycle
finding BUI04-A-CLOSE-01 в `OnClosing`, который должен исправлять А только после
transfer с сохранением visual diff Б. Эта автоматизация не переносит production
source. Остальные 30 View остаются B-reserved до будущей integration review.

Текущий активный объём Б — только B04-R1 в собственном
`tools/validation/ui-parity/**`. Нового visual batch нет. А-DEV-05 закрыт в
source/synthetic-evidence scope; нового функционального этапа А нет.
LegacyParityVisuals/CommandIcons и production gates неизменны.


## Revision 7 — B04-R1 закрыт, 07.10.2026

B guard candidate `d04926889c10ef784ec16b5156b8d311d1d755ea` принят по source review;
исполнитель сообщил 14/14 focused PASS на `466d6120f6074235daf8d3fc5c2b1565dd058359`.
Shared lease/GUI/SQL не запускались, исторические visual receipts не
переаттестованы. B-UI-04 со стороны Б завершён в принятом 96-DPI
SOURCE_REFERENCE_ONLY scope; нового B batch нет.

30 visual View остаются B-reserved до integration decision без новых edits.
`SearchDocumentPickerWindow.cs` остаётся FROZEN_PENDING_EXACT_TRANSFER_TO_A:
ни А, ни Б не меняют его до отдельной передачи принятого B blob. После transfer
lifecycle BUI04-A-CLOSE-01 принадлежит А. Автоматизация не выполняет production
source transfer. Оба агента ждут следующего разрешённого назначения.


## Revision 8 — A-DEV-06 / B-UI-05, 07.10.2026
Эта запись заменяет ожидание revision7. А выполняет [связный поиск/выбор/закрытие](agent-a-search-workflow-8h.md), Б — [адаптацию 30 готовых диалогов](agent-b-dialog-adaptation-8h.md). Около8 часов каждому, без искусственных тестовых повторов.
SearchDocumentPickerWindow.cs передан А exact accepted B blob 44797f398f35f81387274460dea12591b4f3d262 из651c11c; manifest search-picker-transfer-2026-10-07.json. А исправляет BUI04-A-CLOSE-01, сохраняя visual diff. Б больше не меняет picker. Остальные30 exact Views снова активны для visual-only Б; А не меняет их и их публичные contracts. B-only helper/инструменты не трогать А; Б не меняет Core/поведение/инструменты А.
Transfer применяется только к ветке А. В integration обновляются только coordinator documents, product integration/production acceptance не выполняются. LegacyParityVisuals/CommandIcons, B14/browser/DB/shared-stand gates сохраняются. Все screenshots/evidence bundles исключаются из integration/main.


## Review A-DEV-06 — 07.10.2026

[Review](../audits/agent-a-search-workflow-review-2026-10-07.md) candidate `4b3341d1f833817c54f750d2b3ea510b44bc2981`, source/tested `58ff295fa9f03894bbc690ddfb5528dd29439559`: BUI04-A-CLOSE-01 закрыт по source review, A-DEV-06 целиком CHANGES_REQUESTED / GUI_BLOCKED.
А выполняет единый [correction A06-R1/R2](agent-a-search-workflow-review-followup.md): owner-state cleanup при ошибке закрытия и наблюдение DocumentWork shutdown outcome при обычном user-close. После narrow fix только affected regression/scoped build, не повторять полный gate. Reported1965 PASS/205 skipped/14 new included; Windows/SQL/GUI координатором не запускались. GUI остановлен до запуска, новых PNG нет; неизменный preflight blocker не перезапускать и не обходить.
Ownership revision8/exact30 сохраняются. Б продолжает B-UI-05; новых remote результатов нет, локальная работа неизвестна. Нового отдельного этапа/READY_FOR_VISUAL/production integration нет. Source/evidence не переносились.


## Evidence checkpoint A-DEV-06, 07.10.2026

[Checkpoint review](../audits/agent-a-search-evidence-checkpoint-review-2026-10-07.md) head `1acd232d2c5ded91a351d108cb96aa3bf11ac7e4`: executor reported connected synthetic search GUI PASS (3 checks, app exit0, own exit proven, lease returned) on unchanged product/source `58ff295`. PNG/raw receipts remain private TEMP; coordinator did not rerun or visually verify them, so no visual/production acceptance.
Host/focus diagnostics are recorded as evidence only: explicit focus made a private synthetic route pass, but no product fix/root cause for historical F06 is established. F06 and real catalog-worker read remain open.
A06-R1/R2 remain active because diff after assignment contains no product/test correction. A must implement the existing single correction batch and focused regressions; do not repeat portable1965 or connected search GUI. Ownership revision8/exact30 remain unchanged. B continues B-UI-05; no new B product remote result. No source/evidence transfer or product integration.


## Приоритетное поручение 07.10.2026 11:06 МСК — завершение и merge

Действует [порядок завершения, merge и новых веток](merge-and-branch-rotation-2026-10-07.md). А заканчивает A-DEV-06/A06-R1/R2 без нового большого этапа. Б заканчивает B-UI-05, после review без ошибок ждёт А; новые формы не выдавать. После приёмки обоих координатор выполняет проверенное объединение в codex/docview-rewrite без screenshot evidence, создаёт две новые ветки от общего merge SHA, публикует команды перехода и независимые задания по текущей схеме А=функционал/UI, Б=визуал готовых форм. Старые ветки и local work сохранять. До merge ownership revision8/exact30 не меняется. Это прямое разрешение координатору на условную integration, заменяющее прежние docs-only ограничения; production/deploy/main gates не открываются.


## Уточнение пользователя 07.10.2026 11:17 МСК — обязательная проверка после merge

После публикации merge в codex/docview-rewrite координатор выдаёт А MERGE-VAL-02: проверка точного integration SHA, Windows-сборка и прогон тестов объединённого результата. Б ждёт. **Новые рабочие ветки и задания не создавать до успешного завершения проверки А и review отчёта.** FAILED/BLOCKED/пропущенные обязательные проверки не разрешают переход. При ошибках — исправление и проверка обновлённой integration-базы. Предварительные проверки до merge этот этап не заменяют. Подробности в [порядке merge](merge-and-branch-rotation-2026-10-07.md). Текущие A06-R1/R2 и B-UI-05 продолжаются без изменения scope.


## Revision 9 — merge candidate / ожидание, 07.10.2026
А06-R1/R2 закрыты source review; B-UI-05 принят в source/SIMULATED_LAYOUT scope, final native AFTER pending. [Review](../audits/pre-merge-review-2026-10-07.md).
Candidate c206046d17ea06974bea32bbd89d40ec3561682d сохраняет exact30 B Views/CompletedDialogVisuals и последующие A functionality; screenshot evidence исключены до публикации дерева.
А получает [MERGE-PRE-02](merge-candidate-validation-2026-10-07.md): clean detached candidate, scoped build/tests, final native AFTER B и owner/child smoke. Это read/test разрешение на B инструменты, не право менять B product. При обнаруженном дефекте — report и адресная передача координатором. Б WAITING_FOR_MERGE;30 Views/helper frozen, общий стенд не занимает. Coordinator docs-only carrier А удерживает candidate как дополнительного parent; product tree в старой A-ветке не заменяется.
Integration product ref ещё не обновлён. После принятого candidate SUCCESS — merge и обязательная отдельная команда А MERGE-VAL-02 на опубликованный integration SHA с полным suite. Б ждёт. Новые рабочие ветки/этапы только после post-merge SUCCESS/review. Native/high-DPI/legacy/production ограничения не закрыты; no-force/main/deploy/submodule/SQL/schema/browser/B14 gates сохраняются.


## Revision 10 — merge опубликован, MERGE-VAL-02, 07.10.2026
Product merge `00a1dec5a33d4965c636c0ff0abdc625ad71341b` опубликован после accepted MERGE-PRE-02: [review](../audits/merge-validation-2026-10-07/candidate-coordinator-review.md). Source/tests/tools exact candidate;306 evidence paths/284 PNG исключены. А получает [MERGE-VAL-02](post-merge-validation-2026-10-07.md) на этот exact integration SHA, full current tests и применимые GUI/SQL gates. Разрешён read/test всего merge и минимальный validation-only tools/validation/post-merge/**; product/source fixes требуют отдельной correction-передачи. Б WAITING_FOR_POST_MERGE_VALIDATION, exact30/helper frozen, общий стенд не занимает. Candidate native runtime принят как executor-reported; independent native visual/production/legacy/high-DPI acceptance не заявлена. Новые ветки/большие этапы только после SUCCESS post-merge и review. Старые refs/local/untracked work сохраняются.



## Revision 11 — исправления после merge поручены Б, 07.10.2026

Последнее поручение пользователя заменяет ожидание Б: [MERGE-FIX-B-01](agent-b-post-merge-corrections-2026-10-07.md). Б временно владеет точными lifecycle files/associated regression tests и validation guards/wrappers перечисленными в задании; это разрешённые функциональные corrections, не новый visual batch. А WAITING_FOR_B_POST_MERGE_CORRECTION и стенд не занимает. Остальные30 forms/визуальные helpers frozen. Б работает на exact integration product baseline в существующей ветке с перенесёнными A tools как correction input. Старые B-only evidence сохраняются в истории по pinned SHA, в новый carrier не копируются. Интеграция patch только координатором; последующая проверка нового integration SHA снова у А. Новые ветки только после итогового SUCCESS А и review. Все DB/privacy/native/browser/production ограничения сохраняются.


## Revision 12 — новые ветки и Legacy IE, 07.10.2026 16:49 МСК
Прямое поручение пользователя заменяет предыдущие wait/no-rotation решения: А A-IE-01 в codex/agent-a-legacy-ie, Б MERGE-FIX-B-01 в codex/agent-b-merge-fixes. Точные paths в заданиях, без пересечений. А: Browser.Contracts/Wpf/LegacyHost/Infrastructure.Browser, config, ElectronicFormDisplay/WorkflowWindow, Program.cs/csproj/solution browser wiring, browser tests, tools/validation/legacy-ie. Б: DocumentWindow/DocumentContentSurface/ThumbnailLane/DocumentWindowViewModel/PreviewViewModel/OwnedWindow helpers и их узкие tests; post-merge/workspace/shared guard corrections. А не меняет эти B files и их public lifetime contract. Б не меняет browser roots/wiring/projects. Общие coordinator docs — координатор. Старые audit/agent refs сохраняются в ancestry новых веток и разрешены к удалению; old local work/evidence не трогать. Общий Windows stand последовательно, Б приоритетен; А source/isolated tests продолжает. Коррекции Б интегрируются отдельно от IE; final corrected integration validation А остаётся обязательной. Это не приёмка MERGE-VAL-02 и не browser production rollout.
