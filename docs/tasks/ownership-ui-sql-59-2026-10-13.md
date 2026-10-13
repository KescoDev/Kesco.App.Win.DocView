# Разделение UI59 / SQL-PAGE-ROTATION59 — 13.10.2026 18:23 МСК

Это уточнение заменяет широкое назначение Б59 в пересекающихся файлах. А и Б работают в существующих отдельных ветках59; integration не меняют. А: `codex/agent-a-sql-59-2026-10-13`; Б: `codex/agent-b-ui-forms-59-2026-10-13`.

## А — единственный редактор
- `src/DocView.Presentation.Core/PreviewViewModel/` — все partials и новые page/session state helpers: загрузка, page navigation/rotation, запросы и generation.
- `src/DocView.Presentation.Core/DocumentEditorViewModel/` — все файлы кроме безусловно protected host; только необходимые изменения render/rotation/SQL и принятые B navigation handoffs.
- `src/DocView.Application/Content/`, `src/DocView.Application/DocumentEditingSession/`; `src/DocView.Application/Signatures/` — только read/render отделение от signing/write preflight.
- `src/DocView.Persistence.SqlServer/Content/`, `src/DocView.Persistence.SqlServer/Signatures/` — чтение отображения; SQL-провайдеры вне этих групп только после записи точного path в handoff координатору.
- Новые Domain/Application DTO/contracts для snapshot/rotation, отдельные A59 tests/helpers.
- Central SQL120/executor/deadline — frozen, не менять в рамках оптимизации. Mutation semantics/commit authority остаются.

## Б — единственный редактор
- Presentation.Wpf целиком в рамках B59, включая MainWindow/Program/Content/DocumentEditor/панели/иконки/списки/внешние папки/сканер/forms и ресурсы/csproj.
- Presentation.Core Archive/Search/FoundSearch/Content (thumbnail lane)/ElectronicForms и соответствующие UI models, Application Workspace/Acquisition/ElectronicForms, Infrastructure Acquisition/Preferences/Browser/ElectronicForms; Browser.*.
- Существующее B59 право не распространяется на A-owned PreviewViewModel/DocumentEditorViewModel и content/signature SQL/read/session файлы выше.
- Б59-05 остаётся задачей Б по end-to-end результату навигации: Б исправляет UI focus/selection/виртуализацию и выявляет root cause; **A-owned изменения передаёт точным patch**, А применяет в своей ветке и проверяет с render/session/rotation. Нельзя молча отменить/отложить навигационный пункт из-за нового owner.

## Стыки без параллельного редактирования
- А сначала публикует `docs/handoffs/agent-a-59/image-load-contract.md`: scope/generation/snapshot lifetime, render API, requested vs published identity, per-page rotation, причины invalidation; сохраняет совместимый public API где возможно.
- Б передаёт `docs/handoffs/agent-b-59/navigation-and-focus.md` с base SHA, exact paths/patch и expected behavior для A-owned изменений.
- Удаление лишнего refresh на Activated/focus: А анализирует цепочку, Б вносит точный WPF patch. Portable data/session protection делает А. UI изменения для rotation bindings также применяет Б по handoff А.
- Один физический файл не редактируется одновременно. Ни whole-branch merge/cherry-pick чужого product, ни копирования набора чужих файлов в свой commit. Для проверки допустим отдельный immutable combined snapshot с manifest; product commits сохраняют ownership.
- Если у Б уже есть локальные изменения в переданных А файлах, сохранить их и выдать patch; не reset/clean и не терять работу. Для узкого изменения ownership нужен новый явный coordinator handoff.

Protected `src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditingHostService.cs` не читать/не менять ни одному; только metadata. Общие AGENTS/START/state/этот ownership — координатор. Факсы paused. Оптимизация SQL не меняет утверждённую поставку.
