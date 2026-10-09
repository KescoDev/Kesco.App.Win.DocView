> **Уточнение пользователя 09.10.2026 19:49 МСК.** Findings ниже сохраняются, но широкое назначение A-POST-MERGE-06 отменено. Это замечания к готовности продукта, не доказанные ошибки merge. Сейчас А выполняет только [MERGE-ONLY-06](../../tasks/agent-a-merge-only-validation-2026-10-09.md) в integration; затем [два независимых пакета](../../tasks/post-merge-parallel-plan-2026-10-09.md). Раздел «Следующее действие» ниже исторический.

# MERGE-VAL-06 — вечерний merge и проверка исходников
Дата поручения: 09.10.2026, 19:32 МСК. Статус: **MERGED; SOURCE_REVIEW_CHANGES_REQUESTED; COMBINED_RUNTIME_NOT_RUN**.

Пользователь остановил обоих агентов после длительной работы и поручил объединить их промежуточные коммиты, затем проверить результат и подготовить исправления агенту А. Этот merge сохраняет незавершённый код и честные ограничения отчётов; он не является приёмкой B1–B20 или production release.

## Точные версии

| Версия | SHA |
| --- | --- |
| Integration до merge | 4bfef4d3d5a0f8f8bb136e915141a2c0652a7784 |
| А, остановленный checkpoint | d5cf8710482b5416dfc022d40d8faaf78312af61 |
| Б, остановленный checkpoint | 5d115962ac465dcf778cb209b0969ec5a839ffdd |
| Объединённый product commit | **5109c92cdec23a9255cfcdff52d11a9982e2ff27** |
| Product tree | aa89a12832c90609378ca56a74c052a448d6790c |
| Общий merge base | aa25842a54a1e18d282678d8ab4bee509bb03d27 |

Merge commit имеет три родителя: прежнюю integration, А и Б. История не переписана, force-push не применялся. Текущие agent heads перепроверены непосредственно перед merge. В совокупности относительно общего base затронуто 309 путей; относительно прежней integration опубликовано 293 изменения. На 11 путях пересекались изменения; реальных текстовых конфликтов было 7 hunks в 5 файлах.

## Разрешение пересечений

- Program/MainWindow: сохранены language/preferences А и context-send/selection-authority Б. Новые необязательные параметры Б стоят перед language; основной вызов передаёт все три значения. Существующие вызовы без этих параметров совместимы; сборка объединённой версии ещё требуется.
- DocumentWindow: сохранены A initialization/preferences и B loaded barrier/message action. Initial теперь запускает InitializeWithPreferencesAsync, публикует loaded, затем ожидается; close отменяет и actionLifetime, и placementUpdates, сохраняя обе цепочки очистки.
- ArchiveShell, DocumentWindowViewModel, MessageReadViewModel, MainWindow.Layout/Startup и MessageRead tests объединены трёхсторонне; обе ветки изменений сохранены.
- DIV: сохранены обе независимые группы, включая DIV-165 registry/TLS и DIV-200/201 Б; повторных заголовков DIV нет.
- logging.md: актуальное описание common-компонентов А сохранено; отсутствие реальной boundary/UI integration указано явно.

Проверено полное дерево: все 2430 non-tree entries присутствуют; вне 11 разрешённых пересечений каждый blob/mode соответствует выбранному исходному entry, непредусмотренных замен нет. Submodules не изменены. Защищённый src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditingHostService.cs сохраняет blob abf9a00dd0f61be53ee2f8530d805368d6b83e76 во всех исходных и итоговом деревьях. Локальные/untracked файлы агентов не затрагивались.

## Что фактически проверено

Координатор прочитал финальные stop/handoff отчёты, сравнил Git деревья, разрешил все пересечения и проверил ключевые startup/composition, SQL executor, настройки, child-window, post-save form и logging paths объединённого кода. Просмотрены изменения common policies, независимых DB factories, legacy splash asset handoff и B remediation closure. Проверки конфликтных маркеров, JSON рассмотренных файлов, уникальности DIV и tree integrity прошли.

**В среде координатора нет dotnet SDK и Windows/WPF; объединённая версия здесь не собиралась, unit/GUI/SQL тесты не запускались.** Проверки агентов относятся к отдельным исходным SHA/binary hashes и не переносятся автоматически на 5109c92cdec23a9255cfcdff52d11a9982e2ff27. Частные screenshots/receipts не скачивались и не были независимо просмотрены. Числа перекрывающихся тестовых прогонов не суммируются.

А сообщает 150 focused cases, отдельные 19 SQL/settings GUI и 29 splash GUI checks; последующее registry/TLS исправление — 15 cases и SELECT 1 для DS_user/doc/person. Это scoped agent evidence. DS_buh пользователь подтвердил недоступным; повторный smoke этой БД автоматически не назначается. REG_SZ/REG_EXPAND_SZ и default TrustServerCertificate=true при отсутствии явного значения сохранены из последнего исправления А; explicit false сохраняется. Метаданные SELECT 1 не доказывают native business operations или SQL2008R2.

Б сообщает **11 FIXED_SCOPED, 10 PARTIAL**. Последний R08 f17d0f21 — build-only WIP; его новые paths не имеют focused/runtime acceptance.

## Подтверждённые замечания и остатки

### M09E-01 — P1, SOURCE_CONFIRMED

**Роли DS_user и DS_person не подключены к рабочей composition.**

[src/DocView.Presentation.Wpf/Program.cs:126](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/src/DocView.Presentation.Wpf/Program.cs#L126); [src/DocView.Presentation.Wpf/Program.cs:384](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/src/DocView.Presentation.Wpf/Program.cs#L384).

Построить source-backed карту потребителей и передать независимые executors по исходным legacy ролям. Не определять роль только по имени таблицы в трёхчастном SQL.

### M09E-02 — P1, SOURCE_CONFIRMED

**SQL diagnostic session и UI не подключены к настоящим SQL boundaries.**

[src/DocView.DataAccess/SqlServer/SqlDatabaseExecutor.cs:91](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/src/DocView.DataAccess/SqlServer/SqlDatabaseExecutor.cs#L91); [src/DocView.Presentation.Wpf/Preferences/SqlErrorNotificationPresenter.cs:45](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/src/DocView.Presentation.Wpf/Preferences/SqlErrorNotificationPresenter.cs#L45).

Одна session на запуск; публикация connection/execution/timeout из всех реальных executor paths, общий 30s admission до лога и UI. Не терять первые ошибки до видимости главного окна.

### M09E-03 — P2, SOURCE_CONFIRMED

**Legacy splash существует отдельно, но не вызывается при запуске.**

[src/DocView.Presentation.Wpf/Program.cs:126](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/src/DocView.Presentation.Wpf/Program.cs#L126); [src/DocView.Presentation.Wpf/Program.cs:686](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/src/DocView.Presentation.Wpf/Program.cs#L686).

Подключить existing presenter до тяжёлой startup работы после admission main owner, закрывать по реальной готовности/error/cancel/shutdown.

### M09E-04 — P2, SOURCE_CONFIRMED_AND_AGENT_ACKNOWLEDGED_WIP

**Post-save eform handoff не подтверждает initialization и повторно использует устаревший viewer.**

[src/DocView.Presentation.Wpf/MainWindow/MainWindow.ElectronicForms.cs:15](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/src/DocView.Presentation.Wpf/MainWindow/MainWindow.ElectronicForms.cs#L15); [src/DocView.Presentation.Wpf/DocumentWindow/DocumentWindow.Actions.cs:18](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/src/DocView.Presentation.Wpf/DocumentWindow/DocumentWindow.Actions.cs#L18); [src/DocView.Presentation.Wpf/MainWindow/MainWindow.Features.cs:68](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/src/DocView.Presentation.Wpf/MainWindow/MainWindow.Features.cs#L68).

Свежие facts/catalog/authority при reuse, наблюдаемый результат initialization/ownership, корректные revoke/cancel/parent close без повторения уже committed Save.

### M09E-05 — P2, SOURCE_CONFIRMED

**LoadMessagesFirst обходится вне Work.**

[src/DocView.Presentation.Core/Archive/ArchiveWorkspaceViewModel.cs:202](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/src/DocView.Presentation.Core/Archive/ArchiveWorkspaceViewModel.cs#L202); [src/DocView.Presentation.Core/Archive/ArchiveWorkspaceViewModel.cs:317](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/src/DocView.Presentation.Core/Archive/ArchiveWorkspaceViewModel.cs#L317).

Подключить единый RunContentSelectionAsync к non-Work selection paths с original cancellation/latest-selection semantics.

### M09E-06 — P2, REPORTED_INCOMPLETE_VALIDATION_AND_CONSUMERS

**B19 full-path UI и часть settings consumers не завершены.**

[docs/audits/agent-a-b19-b20-domain-2026-10-09.md](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/docs/audits/agent-a-b19-b20-domain-2026-10-09.md); [docs/features/b19-b20/settings-inventory.md](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/docs/features/b19-b20/settings-inventory.md).

Разделить известные неподключённые consumers и unverified UI. Исправить фактические product defects после узкого воспроизведения; не объявлять неудачу foreground/UIA доказанным product bug.

### M09E-07 — P2, SOURCE_CONFIRMED_DOCUMENTATION_DRIFT

**B20 acceptance matrix содержит прежние OPEN статусы всех 21 BGA.**

[docs/features/b19-b20/acceptance-matrix.md](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/docs/features/b19-b20/acceptance-matrix.md); [docs/audits/b01-b18-remediation-2026-10-09/closure.json](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/docs/audits/b01-b18-remediation-2026-10-09/closure.json).

Согласовать текущую матрицу с 11 FIXED_SCOPED и 10 PARTIAL, сохранив исходный audit и отдельные domain/runtime gates.


Уточнения к M09E-01: Program создаёт один Documents executor и Accounting executor; пользовательские/справочные потребители по-прежнему получают общий database. Наличие Resolve(Users/Persons) в библиотеке не подключает эти роли. SqlOperatorLanguageStore дополнительно агрегирует message/fax/workflow preferences: не переносить всю обёртку в другую БД без проверки каждого исходного caller/SQL pattern.

Уточнения к M09E-02: Program не создаёт SqlDiagnosticSession/SqlErrorNotificationPresenter, executor не принимает publisher и напрямую вызывает LogError для каждого SQL failure. Поэтому новые флаги и 30s admission не обеспечивают требуемое поведение на реальных запросах. Кроме этого, presenter.Deliver очищает pending при !owner.IsVisible: при раннем подключении можно потерять первую startup ошибку; повтор уже подавлен session cooldown. Нужен явный startup delivery/lifetime contract, без повторного SQL и без таймерного replay.

Уточнения к M09E-04: OpenCapturedFeatureAsync регистрирует и показывает Window, но не ждёт результата form initialization; OpenSavedFormNativeAsync возвращает None по одному IsVisible. Существующий DocumentWindow при reuse не refresh-ится, а SelectElectronicFormAsync ждёт только старый initial. Это source-confirmed незавершённость, совпадающая с stop-report Б; реальные права/браузерные отказы в данном review не воспроизводились.

## Перенос незакрытого backlog Б

Каноничный stopped snapshot: [closure.json](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/docs/audits/b01-b18-remediation-2026-10-09/closure.json) и [stop-handoff](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/5109c92cdec23a9255cfcdff52d11a9982e2ff27/docs/audits/b01-b18-remediation-2026-10-09/stop-handoff-2026-10-09.md).

| Остаток | Что завершить |
| --- | --- |
| BGA-001 / R01 | Native requested-page path, callback/replicate/tray/console согласно активному legacy. Print IPC no-op не превращать в печать |
| BGA-005/006 / R04b, P1 | Native replace/copy/previous printed rendition, merge/delete full-facts adapters, исходная SQL matrix и recovery |
| BGA-007/008 / R04b | Native remainder replacement и missing-group continuation |
| BGA-014 / R08 | Electronic-form-only print producer и source-backed renderer handoff; реальные renderer endpoints отдельно |
| BGA-016 / R08 | M09E-04, captured committed identity и фактический window/browser lifetime |
| BGA-018/019/020 / R09 | Узкое воспроизведение cold-worker/readiness/maximize/DPI; это подозреваемые исторические сбои, а не новые воспроизведённые дефекты |

11 FIXED_SCOPED: BGA-002, BGA-003, BGA-004, BGA-009, BGA-010, BGA-011, BGA-012, BGA-013, BGA-015, BGA-017, BGA-021. Их исходная evidence сохраняется; изменённые integration seams требуют адресных регрессий. Полностью повторять уже принятые независимые матрицы без причины не нужно.

## Следующее действие

[Задание А](../../tasks/agent-a-post-merge-corrections-2026-10-09.md), **A-POST-MERGE-06**. А получает единое владение исправлениями и shared composition; прежнее резервирование этих файлов за Б для этого задания снято. Б остаётся остановлен. Задание подготовлено к возобновлению, координатор не запускал агента.

Публикация новых пакетов, реальные EWS/принтер/UDC/fax/scanner/web endpoints и развёртывание в домене не инициировались. B20/production acceptance остаются открытыми. Default cache OFF, schema/column checks OFF, DB server-visible patterns и независимый owned cleanup сохраняются.
