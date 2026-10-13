# Дополнение57/5 — обязательный выбор состава поставки

13.10.2026 12:56 МСК. Перед публикацией дистрибутива спросить пользователя, включать ли **BrowserHost, LegacyBrowserHost, Runtime и deployment**, каждую опцию отдельно. Уже заданный пользователем состав этой поставки/действующий профиль повторно не подтверждать. **Без Runtime означает установленный системный .NET 10 Desktop Runtime x64** и соответствующую framework-dependent сборку всех включённых процессов, а не удаление папки из private-runtime пакета. [Полное общее требование PUB-COMPOSITION-01](publication-composition-requirements-2026-10-13.md). Это не запрос разрешения на обычные build/test/Git push и не команда публиковать сейчас. Общие publish/build изменения у А, browser handoff у Б; текущие задачи/ветки сохраняются.

---

# Дополнение57/4 — электронные формы, 13.10.2026 11:58 МСК

Б ACTIVE [B57-05…07](agent-b-electronic-forms-57-2026-10-13.md): действия на формах без SignalR, исчезновение после загрузки SignalR формы (причина не доказана), полное соответствие initial GET URL/параметров legacy. Это functional fixes текущего пакета до расширения остаточного SQL аудита; остальные57задачи сохраняются.
Б owns ElectronicForms Application/Infrastructure/Core/browser hosting/policy/native protocol и WPF ElectronicForms кроме NativeBrowserWaitProjection.cs/DesktopPageLoadObservation.cs у А. **Все native browser behaviour/icon/cursor hook files у Б**: А передаёт needed icon/cursor patch, Б применяет. А сохраняет MainWindow.ElectronicForms.cs/остальной MainWindow/surfaces/Program/composition/shared csproj и global-to-panel cursor routing. Existing APIs совместимые; один physical file один owner. Точное разграничение в новой задаче выше прежней широкой передачи native icon wiring А. SignalR connection после Loaded не влияет на wait курсор и сам по себе не должен выгружать форму.

---

# Дополнение57/3 — снятие подписи штампа, 13.10.2026 11:31 МСК

Б дополнительно исправляет [B57-04: stale image после снятия подписи со штампом](agent-b-stamp-removal-refresh-57-2026-10-13.md). Основной владелец non-UI signature producer/Core/Signatures + preview/overlay/cache Б, WPF signature pane/MainWindow/surface стык А через exact handoff. После confirmed removal обновляются полноразмерный кадр/ROI и подписи; base-only thumbnails не перезагружаются. Причина пока не установлена. Условия57/2 и задачи обоих сохраняются.

---

# Дополнение57/2 — 13.10.2026 11:25 МСК

А дополнительно выполняет [иконки DocView, X→minimize, panel wait cursor и legacy варианты](agent-a-shell-cursor-variants-57-2026-10-13.md), пункты A57-06…09, в той же ветке. Б продолжает57, ветки не меняются.
А единолично owns tray/main-close/explicit-exit/icons/application resources/associated csproj, UI/native browser panel cursor projections и, при доказанной необходимости, additively shared DatabaseActivity owner routing. Прежний frozen запрет снят только для этой cursor локализации; счетчики/cleanup/API совместимость сохранить, DatabaseAwareDeadline/SQL120 не менять. Б не редактирует эти файлы, producer hooks передаёт А как exact handoff. Variant glyph/date/order А реализует в owned UI projection/surface, без самовольной правки B content/SQL/state files.

---

# План57 — Сканер и единые списки / PDF-миниатюры, клавиатура и SQL
13.10.2026 11:02 МСК. Merge считается выполненным по прямому решению пользователя. [Review](../audits/postmerge-review-57-2026-10-13/coordinator-review.md).
Общая product база **9b1643a2680d313c4e9d768225d5fd3e19abceb1**, tree **13b3f6f04389a64a7066b821619cd9aecfa1da5c**. Coordinator assignment commit поверх меняет только docs.

## Активные задания
- А: **A-SCANNER-UI-57**, ветка **codex/agent-a-scanner-ui-57-2026-10-13**, [задание](agent-a-scanner-ui-57-2026-10-13.md).
- Б: **B-PDF-NAVIGATION-SQL-57**, ветка **codex/agent-b-pdf-navigation-sql-57-2026-10-13**, [задание](agent-b-pdf-navigation-sql-57-2026-10-13.md). Включает остаток прежнего B-SQL-OPTIMIZATION-56 с учётом уже выполненных Б изменений.
Прежние A55/A56 ACTIVE и B WAIT отменены. Оба безопасно переходят в свою новую ветку, сохраняя local/untracked/experiments. В integration больше не правят. Старые ветки не merge/rebase, main/legacy/submodules/tags не меняют. No force/reset/clean. Публикация задания не запускает процессы.

## Один physical file — один владелец
А:
- MainWindow/**, DocumentWindow/** (только UI этих требований), WPF Content/DocumentContentSurface*.cs, DocumentEditor/DocumentEditorSurface*.cs, Signatures/DocumentSignaturesPane.cs, Controls/CommandIcons.cs и shared list style/resources, Workspace/Core Archive/Preferences list profile UI, tree/scanner/files navigation.
- Application/Workspace/**, Infrastructure/Preferences/*WorkspaceDisplay* и *ExternalListProfile*, Infrastructure/Acquisition/ExternalDirectoryAccess.cs, scanner folder discovery/catalog/DTO и их settings/registry-read adapters. Никаких fax изменений.
- **PreviewViewModel.Commands.cs** и при необходимости новый **PreviewViewModel.Rotation57.cs** — для добавления левого поворота. Использовать existing LoadAsync/display contracts; все остальные PreviewViewModel files у Б. Не менять их ради toolbar.
Б:
- WPF Content/ThumbnailLane.cs, ThumbnailTilePanel.cs, ThumbnailVisuals.cs; DocumentEditor/EditorThumbnailLane.cs, относящиеся к viewport/navigation coordinators вне A surfaces.
- Core Content/**, Core DocumentEditorViewModel/** КРОМЕ protected host, Core PreviewViewModel/** КРОМЕ Commands.cs/Rotation57.cs у А.
- Application/Content/**, Application/DocumentEditingSession/**, Imaging.Contracts/backends, Infrastructure/EditingWorkerTransport/** и ProcessEditingArtifactProvider/**, runtime session/renderer adapters; SQL provider/read-service оптимизации вне A Workspace/scanner scope, общий DataAccess/диагностика только причинно необходимые. DatabaseAwareDeadline/CommandTimeout frozen; Activity/UI cursor routing исключительно А по дополнению11:25.
- Application/Signatures/DocumentStamp* / signatures services и связанные providers — Б для продолжения operation-local SQL review. WPF signature layout — А.
Shared Program/startup/composition/csproj — А; Б передаёт точный minimal patch/API handoff при необходимости. A surface files нельзя параллельно править Б для keyboard/viewport wiring: handoff в docs/handoffs/agent-b-57/; обратный handoff А в docs/handoffs/agent-a-57/. Независимые изменения продолжать, не ждать всю чужую ветку.
Existing dedicated tests следуют владельцу production subject; смешанные tests редактирует один явно записанный в handoff владелец, иначе добавить отдельный scoped test file. New tools/tests/report roots каждого отдельные. Общие AGENTS/START/state/план/реестры — координатор; агенты подают отдельные proposals.
Точная перекрывающаяся точка уже разделена: А toolbar/visibility + Commands.cs; Б state machine/navigation/cache + PreviewViewModel.cs. Публичные сигнатуры existing commands/LoadAsync не менять без handoff.

## Общие правила
Сканер: пользователь прямо заменил lazy subtree на полное рекурсивное чтение при выборе. Асинхронность/виртуализация UI/постепенная доставка уже найденных узлов допустимы, зависимость перечисления от раскрытия/скролла запрещена. Это не разрешение заранее декодировать каждый файл.
Один общий вид/настройки всех нефаксовых document lists главного окна; не отдельные одинаково выглядящие профили. Правые panes при0/>1 document selection скрыты целиком.
Thumbnail access/version/copies checks только при image load; rotations missing group одной выборкой. Не вернуть per-page SQL ради PDF/keyboard fix. Base-only, без stamps/наложенных annotations; baked pixels сохраняются; full-view/save/print/export сохраняют overlays. Full-page cacheOFF/default Managed.
CommandTimeout120 central, каждый actual SQL сопровождается общим wait cursor до cleanup, outer budgets/caller cancel прежние. SQL2008R2/legacy server effects/schemaOFF, independent registry-first DS, raw console/protected file logs/SingleInstance прежние.
Protected src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditingHostService.cs не читать/менять/хешировать. DatabaseAwareDeadline frozen; узкое изменение DatabaseWaitCursor/при необходимости additive DatabaseActivity разрешено только А по дополнению11:25. Факсы/close122 paused; стиль существующего shared ресурса не повод реализовывать/проверять fax workflow.
Никаких production writes/DDL/ACL/registry changes ради теста, deployments или foreign process cleanup. Own finite processes/fixtures, без общего stand lock. Focused tests и нужные GUI действия; не Full/corpus/soak. Реальную недоступную среду отмечать отдельно от source/synthetic PASS.
После отчётов обоих — coordinator review. Merge агентам не разрешён.
