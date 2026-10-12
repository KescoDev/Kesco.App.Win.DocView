# Актуальное уточнение — revision52

Продолжать по [плану завершения52](parallel-completion-52-2026-10-12.md), [A52](agent-a-desktop-completion-52-2026-10-12.md) и [B52](agent-b-thumbnail-completion-52-2026-10-12.md) в прежних ветках. Новая карта передаёт Б известные session/cache/editor стыки и разрешает А pinned prerequisite cursor. При конфликте52 имеет приоритет; прежние незакрытые требования сохранены.

---

# Дополнение revision51 — 12.10.2026 15:32 МСК

Пользователь утвердил миниатюры **без штампов из БД и без наложенных аннотаций**, в том числе встроенных TIFF/Wang и PDF. Впечатанные в базовые пиксели отметки остаются. Основной просмотр/редактор слоёв/печать/export/save сохраняют все требуемые слои.
Б выполняет [B51: base-only миниатюры и обновление без полной перезагрузки](agent-b-thumbnails-base-only-51-2026-10-12.md) в своей текущей ветке, дополнительно к B50. При конфликте B51 выше общего прежнего требования «все слои» **только для миниатюр**. В B51 перечислены точные thumbnail/Core/cache/WPF/editor paths, переданные исключительно Б; А их не редактирует, остальные границы B50 сохранены. Получить обновление заданий, сохранить local/uncommitted work; уже начатые пересечения передать через exact handoff. Публикация задания не является product fix или merge.

---

# Revision50 — две независимые ветки, 12.10.2026 14:39 МСК

Поручение пользователя: создать отдельные ветки и перенести задания; Б исправляет вид списка найденных, залипающий wait cursor при переходе/загрузке найденных, отображение TIFF со штампами/аннотациями и достаточность диагностики без передачи исходных файлов.
Product baseline обеих веток: **8b1832f3f1c735c121bb5319a9e088c21e20da5f**. Новые назначения не объявляют весь baseline принятым.

| Агент | Ветка | Задание |
|---|---|---|
|А|codex/agent-a-forms-ui-2026-10-12|[A-FORMS-UI-50](agent-a-forms-ui-50-2026-10-12.md)|
|Б|codex/agent-b-found-tiff-2026-10-12|[B-FOUND-TIFF-50](agent-b-found-tiff-50-2026-10-12.md)|

А больше не пишет product в integration; прежнее разрешение L49 прекращено этим назначением. Б возобновлён в новой ветке только в scope B50. Ordinary commits/push только собственной новой ветки. Merge/integration/main/чужие refs/submodules/tags не менять. Оба задания, общая карта владения и START опубликованы в новых ветках. Старые файлы L49 остаются историей/детальными требованиями, их распределение уточнено здесь.

## Перед началом

Получить remote refs и новые документы. Сохранить local/untracked/experiments и уже начатую работу, не reset/clean/force/rebase. Новые branches уже созданы координатором, не создавать их заново от случайного HEAD. Если рабочее дерево мешает безопасному switch, использовать отдельный worktree/сохранённый обычный commit.
А инвентаризирует уже начатые L49 TIFF/shared-cursor изменения: **не выбрасывать**, но не продолжать их в новой A-ветке. Передать Б список paths, exact commit/diff и назначение через собственный handoff. Б не импортирует автоматически moving ветку А. Сохранить исходный uncommitted вариант до подтверждённого переноса. Если пересечение нельзя перенести без изменения чужого файла, закончить независимые части и запросить точную передачу владения у координатора.
Ни один агент не пишет AGENTS/START/coordination-state/общий plan; это координатор. Свои reports/handoffs разрешены.

## Один физический файл — один владелец

**А**:
- ElectronicForms, browser hosts/contracts/Wpf и Infrastructure/Browser/Configuration browser files, browser logging/IPC additions.
- MainWindow.cs, MainWindow.Layout.cs, MainWindow.Search.cs, MainWindow.ExternalFiles.cs, MainWindow.Features.cs, MainWindow.Signatures.cs и прочие main partials **кроме перечисленных Б ниже**; общий Program.cs/desktop composition.
- Wpf Content/DocumentContentSurface*, document/editor/signature/child windows и их ownership/focus; SourceSearchWindow/OwnedSearchActivation и диалоговая lifetime часть.
- Core ArchiveWorkspaceViewModel.cs/.ExternalFiles.cs/.Navigation.cs и external file/scanner folder/navigation/zoom/signature models и нужные application file-navigation adapters.
- UI подписей документа/изображения и signature commands/business routing. Это не stamp bitmap/compositor.

**Б**:
- Wpf/Startup/DatabaseWaitCursor.cs; Application/Diagnostics/DatabaseActivity.cs; необходимые минимальные DB scope fixes executor/reader paths и их tests. Общий механизм DB/global wait — только Б.
- MainWindow/MainWindow.Display.cs, MainWindow.ColumnLanguage.cs, MainWindow/ArchiveReadStateColumn.cs; Workspace/DocumentColumnsWindow.cs; отдельные новые helper files для общего document-grid visual/profile, не дубль всего MainWindow.
- Application/Workspace/LegacyDocumentListProfile.cs, соответствующие Domain display profiles, Core WorkspaceDisplayViewModel и Core/Search/SearchResultsViewModel.cs, Application/Search/SearchResultsBrowser.cs и связанные SearchResults reader/simulation/tests в узком найденном defect scope. Права/SQL контракты не менять ради визуала.
- TIFF/Wang decoder/parser/adapter read-render files, Imaging.Contracts/Worker/Managed/Native **только для причинных TIFF/annotation/stamp read/render исправлений и диагностики**, ProcessPageRenderer, EditingWorkerTransport.StampComposition и соответствующие transport diagnostics. Stamp read/overlay/composition сервисы и SQL read metadata — Б; не менять signature writes/UI А.
- Новые image diagnostic projections и narrowly needed SafeLogState/logging field handling только если явной scalar проекции недостаточно. Б не переделывает общий logging policy и не берёт browser logging А.

**Стыки**:
- MainWindow.CreateDocumentGrid сейчас в MainWindow.cs — владелец А. Б сначала проверяет существующий один shared grid и FoundStyle профили. Если требуется извлечь общий helper/изменить wiring в MainWindow.cs, Б публикует минимальный точный hunk/контракт в docs/handoffs/agent-b-found-tiff-50/integration-request.md, А применяет только в своём файле и отвечает своим handoff. А не редактирует реализацию Б. Стороны не делают параллельные версии одного файла.
- Если Б нужен fix в ArchiveWorkspaceViewModel.cs или иной A-owned file для search transition, тот же порядок; если А нужен shared wait/SQL/stamp fix — request Б. Любая передача фиксируется exact paths/commit; независимая работа продолжается. Unapplied hunk не считается законченной интеграцией; в отчёте точный INTEGRATION_PENDING и кто должен применить.
- А не добавляет собственный глобальный Mouse.OverrideCursor/сброс DB count. Browser loading имеет свой view/window/native child busy scope; общий global/DB arbiter принадлежит Б. Прежде чем менять контракт общего cursor coordinator, Б фиксирует его в handoff; А подключается через совместимый adapter без копии общей реализации. SignalR **не участвует** в этом scope.
- DTO для browser diagnostics принадлежат А, TIFF diagnostic DTO — Б. Оба используют явные scalar fields в существующем ILogger, не меняют одни и те же logger infrastructure files параллельно. Если фактический файл не попал однозначно в карту, сначала конкретный ownership handoff, не расширять whitelist на весь src.
- Protected DocumentEditingHostService.cs blob **abf9a00dd0f61be53ee2f8530d805368d6b83e76** никто не меняет/не обходит запрет чтения. Legacy read-only.

## Общие критерии

Факсы paused, close122 DEFERRED; новые focus failures А и stuck cursor Б не означают возобновления старого hang campaign. Никакого Full/profiler/soak. Целевые GUI разрешены для нового scope с конечным own-process supervisor, без общего stand lock/чужого cleanup. В одном сеансе учитывать другой ввод: потеря foreground из-за другого оператора не PASS и не доказательство дефекта; не блокировать чужую работу.
SQL2008R2/legacy server-visible queries/schema checksOFF, independent DS registry-first, default Managed/cacheOFF, SingleInstance SID+session+product, --console GUI+observer, raw console/local-file logging сохраняются. Production writes/ACL/registry/deployment не назначены.
Исходные TIFF предоставить невозможно. Не превращать их получение в обязательный gate и не требовать их повторно. Реализовать доказанные исправления и безопасные synthetic structural regressions; недоказанные реальные cases сохранять REAL_NOT_VERIFIED. Приёмка после получения новых diagnostic logs отдельно, без выдуманного REAL_PASS.
Исходные JSONL/реальные файлы/бинарные дампы в Git не переносить. [Triage](../audits/electronic-forms-tiff-2026-10-12/triage.md) содержит точные ImageId и строки.
Каждый агент сдаёт свой product+tests+report обычным push, затем ожидает review. Merge выполняет координатор отдельным этапом; публикация заданий не запускает внешние процессы.
