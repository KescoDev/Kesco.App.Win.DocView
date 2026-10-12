# План56 — оптимизация обращений к БД после проверки merge
Дата поручения: 12.10.2026 22:16 МСК. Статус: QUEUED_AFTER_A55_REVIEW_AND_BRANCH_SPLIT.
Это публикация следующих заданий, а не начало product работы и не подтверждение A55.

## Порядок
1. А завершает текущее A-POSTMERGE-55 непосредственно в codex/docview-rewrite.
2. Координатор проверяет отчёт и необходимые исправления merge. До принятия этой проверки новые оптимизации не начинают.
3. От одного принятого integration commit создать две отдельные ветки, включающие эти задания. Планируемые имена: codex/agent-a-sql-optimization-56 и codex/agent-b-thumbnail-sql-56. При активации записать точный общий base SHA и actual refs в coordination-state/START. Пока эти новые ветки не созданы.
4. Активировать А56 и Б56 только в назначенных новых ветках. Прежние feature branches и integration для этой работы не использовать.
5. Раздельные отчёты → review → последующее объединение. Никакого автоматического merge агентами.

## Задания и границы
- Б: [B56 — загрузка данных миниатюр группой](agent-b-thumbnail-sql-56-2026-10-12.md). Единственный владелец полного viewer/editor thumbnail пути, его image-load snapshot, source/session/cache/scheduler и связанного чтения metadata/copies/rotations.
- А: [A56 — анализ и оптимизация остальных SQL-обращений](agent-a-sql-optimization-56-2026-10-12.md). Инвентаризация всего приложения разрешена read-only, исправления только вне B56 области.
- Б владеет src/DocView.Application/Content/**, src/DocView.Presentation.Core/Content/**, src/DocView.Presentation.Core/PreviewViewModel/**, src/DocView.Persistence.SqlServer/Content/** и относящимися к миниатюрам editor/session/render/cache/scheduler файлами из B51/B52, их WPF wiring и dedicated tests. Protected host исключён безусловно. Именно Б вносит изменение общей загрузки изображения, если оно нужно для миниатюр; А эти файлы не меняет.
- А владеет остальными причинно необходимыми caller/service/provider изменениями для подтверждённых лишних reads; общий DataAccess/diagnostics — А, только если существующих возможностей действительно недостаточно. Б использует existing executor, central timeout и cursor API без правок.
- Общие Program/MainWindow root composition/csproj/notification dispatch файлы — А. Если Б нужен такой стык, передаёт точный минимальный patch/контракт координатору; А применяет его без собственного переустройства thumbnail цепочки. Не редактировать один physical file вдвоём. Для неочевидного editor/shared path сначала зафиксировать единственного владельца, независимую работу продолжать.
- Shared coordination docs/AGENTS/общие реестры — координатор; агенты публикуют отдельные proposals. Не импортировать moving refs. Одновременные изменения общего SQL workflow и thumbnail pipeline исключены.

## Новое обязательное требование пользователя
Проверки доступа к документу в выбранном разделе, актуальности изображения и расположения архивных копий выполняются при загрузке изображения. Не выполнять их при отрисовке миниатюр, ни до/после каждой миниатюры, ни для каждой видимой группы под другим названием.
Данные поворотов получать одной ограниченной выборкой для группы видимых страниц; при прокрутке — только недостающие страницы. При известных данных rendering не обращается к SQL. Resize сохраняет готовые кадры и меняет раскладку.
Это заменяет старые обязательные per-thumbnail authority/revision checks только в согласованном thumbnail scope. Не переносить отмену проверок на writes, full view, print/export или операции с иными контрактами. Разрешено нужное пакетное read-only получение поворотов из существующих данных; SQL2008R2, права и серверные эффекты других операций сохраняются.

## Общие ограничения
Central CommandTimeout120 только в существующем executor; Connect Timeout отдельный. Frozen DatabaseAwareDeadline/DatabaseActivity/DatabaseWaitCursor без изменений. Каждое фактическое обращение к БД учитывается общим wait cursor до cleanup. Не создавать SQL из UI.
Факсы и close122 отложены. Protected src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditingHostService.cs не читать/изменять. Main/legacy/submodules/tags read-only; local/untracked сохранить; no reset/clean/force/rebase.
Default Managed, full-page cache OFF, schema checks OFF, существующие console/SingleInstance/logging policies сохраняются. Miniatures base-only без stamps/наложенных annotations; полноразмерные выходы слои сохраняют.
Никакого DDL, изменения production данных или прав, автоматических retries записей, нового сервера уведомлений. Общего stand lock нет; bounded собственные процессы/fixtures/cleanup.
Публикация этого плана не запускает агентов и не создаёт будущие ветки до принятия A55.
