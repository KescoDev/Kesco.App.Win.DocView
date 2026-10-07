> Приоритетное изменение пользователя 07.10.2026 16:49 МСК: Б работает в `codex/agent-b-merge-fixes`; А выполняет A-IE-01 в отдельной ветке. Прежнее ожидание А/запрет rotation отменены. Старые refs не воссоздавать. Browser roots, Program.cs, csproj/solution и ElectronicFormDisplay принадлежат А; Б сохраняет свой узкий correction scope. Общий стенд последовательно, Б приоритетен.

# MERGE-FIX-B-01 — исправления post-merge, агент Б

**Выполнять сейчас в новой `codex/agent-b-merge-fixes`. А параллельно выполняет A-IE-01, без пересечения файлов.** Прямое поручение пользователя 07.10.2026: проверить результат А и при ошибках назначить исправления Б. Это исключение из visual-only роли Б для данного correction batch. Новая ветка разрешена последним поручением пользователя; это не приёмка FAILED результата.

[Review](../audits/merge-validation-2026-10-07/post-merge-coordinator-review.md). Pinned результат А: `7808925bb6e817bb9e2812589a779171a8c22646`, tested product `00a1dec5a33d4965c636c0ff0abdc625ad71341b`. Handoff/receipt/tools перенесены exact; [manifest](post-merge-correction-transfer-2026-10-07.json). База src/tests/build в обновлённой B-ветке соответствует объединённому продукту; не возвращаться к старому B product tree.

## 1. Получить назначение, сохранив локальную работу

```powershell
git status --short
git fetch origin codex/agent-b-merge-fixes
$correctionPath = Join-Path (Split-Path (Get-Location).Path -Parent) ('docview-mfix-b-' + [guid]::NewGuid().ToString('N').Substring(0,8))
git worktree add --detach $correctionPath origin/codex/agent-b-merge-fixes
Set-Location $correctionPath
git rev-parse HEAD
git status --short
```

Новая ветка уже создана координатором. Работать/коммитить в этом detached worktree; финальный обычный push `git push origin HEAD:refs/heads/codex/agent-b-merge-fixes`. Если remote продвинулся, fetch/read diff и обычное merge, без force/reset/rebase/clean. Не переносить старые product changes своей локальной B-ветки. Все old refs/evidence/untracked, в том числе DocumentEditingHostService.cs, сохранить.

Читать актуальные AGENTS/state/ownership, testing и stand-data. Сначала проверить baseline manifest и git status; source target каждого run записывать явно. Pinned инструменты hardcode00a1dec: параметризовать expected source SHA/проверку чистоты для нового correction target, сохраняя отказ при mismatch. Нельзя просто удалить exact-source guard или объявить изменённый код тестом00a1dec.

## 2. R1 — обычное закрытие дочернего документа

Воспроизведение из existing WorkspaceComposition Demo: главное окно страница3 → открыть child → child1→2 → обычное Close → actual HWND исчезает. Первый failed run у А: `%TEMP%/docview-mval02-workspace-eeddf3b8b6de4527b08f406412f6b33f`, Demo/result.json и first-failure-43.png. Прочитать доступные first-failure artifacts перед новым run, не уничтожать их.

Установить конкретный незавершившийся/ошибочный stage: activeAction/actionTask, file observer, surface, thumbnails, controller/preview, initial load, финальное WPF Close. Временные typed phase diagnostics без документных данных; проверить sync completion/reentrant Close и cancel-before-drain, но не считать гипотезу root cause без evidence. Реализовать минимальный lifecycle fix с идемпотентным shutdown, наблюдаемыми errors, actual Closed и правильным owner completion. Не увеличивать25s timeout и не выдавать Kill/скрытие окна за исправление.

Meaningful regression: воспроизводит найденную причину, завершается на исправленной версии; покрыть ordinary child close после navigation и owner close, повторный close, failure cleanup в затронутом контракте. Не создавать зеркальные тесты реализации на каждом слое. Использовать существующие helpers, не откатывать A06-R1/R2 и оформление Б.

## 3. R2 — process supervisor, общий ресурс и оставшиеся GUI gates

Изучить first-failure identity-read-failure.json и receipts UNC `%TEMP%/docview-mval02-image-unc-kernel-e6f2edd08b0a49d79685efd48b37adc3` и combined `%TEMP%/docview-mval02-combined-gui-398660d65b054e759e3ec1b95616fb74`. AccessDenied5/ActualExited=null — отказ проверки процесса, не доказанный отказ доступа к UNC-файлам. Не менять ACL/share permissions/OS для обхода.

Установить точный failed API/requested access и принадлежность конкретного процесса. При необходимости использовать documented minimum-access retained handle/явный lifetime контракт вместо чрезмерного запроса прав. Проверить PID reuse, быстро завершающиеся children, parent exit до discovery, второго surviving child и реальный live unreadable descendant. Не подавлять AccessDenied, не фильтровать потомка по имени и не считать null/исчезновение из неполного snapshot доказательством завершения. Foreign processes не трогать. Каждый собственный descendant должен иметь доказуемый ownership и конечный exit; если невозможно — BLOCKED с точным контрактом, а не бесконечные повторные попытки.

Вернуть Global shared-resource lease для Full local/UNC/LostSave/LostDelete: SQL-free runner использует общие archive roots. GUI-only Local применять лишь там, где исключён shared archive/SQL. Сохранить fail-closed preflight после каждого normal/new/abandoned acquire. Удалённая сессия сама по себе не доказывает отсутствие shared-resource конфликта. Нельзя держать lease во внешнем wrapper, если child повторно получает тот же lease. Существующий CompletedDialogStandGuard-session.patch переносить только с проверкой applicability/hash и документировать результирующие tool blobs.

Сделать конечными overall wait, cleanup и redirected stdout/stderr drain, включая случай launcher exited / неизвестный потомок удерживает pipes. Сохранять различие retained-subset exit proof и whole-tree proof; failed/unknown tree не получает StandReleaseSuccess. Не менять failed receipts А, итоговый fresh inventory их не переаттестует.

После подтверждённой correction выполнить один affected native ownership regression и blocked Image Full approved UNC + Combined scoped7 (`ui-self-test`, `shell`, `archive-sql`, `archive-sql-notifications`, `NativeContent`, `EditorConflict`, `SaveRecovery`). Normal exits, own-tree proof и fixture pre/post обязательны. Предыдущий ui-self-test PASS не подменяет остальные6. Если root исправления общей обвязки затрагивает local image lease, выполнить минимальную адресную проверку этого пути, не весь декартов набор GUI.

## 4. Разрешённые файлы и проверки

- Product: `src/DocView.Presentation.Wpf/DocumentWindow/DocumentWindow.cs`, `src/DocView.Presentation.Wpf/Content/DocumentContentSurface.cs`, `src/DocView.Presentation.Wpf/Content/ThumbnailLane.cs`, `src/DocView.Presentation.Core/Archive/DocumentWindowViewModel.cs`; только при доказанной зависимости shutdown — существующие файлы `src/DocView.Presentation.Core/PreviewViewModel/` и lifecycle helpers `src/DocView.Presentation.Core/Search/OwnedWindowLifetime.cs`, `OwnedChildWindowClosure.cs`. Остальной product read-only; иной подтверждённый blocking path записать с точным proposed diff для coordinator transfer, независимую разрешённую работу продолжать.
- Tests: существующие `tests/DocView.Tests/WorkspaceCompositionTests.cs`, `PreviewTests.cs`, `OwnedWindowLifetimeTests.cs` и один при необходимости новый `DocumentWindowShutdownRegressionTests.cs`. Только affected regression, не переписывать общие assertions.
- Validation: `tools/validation/post-merge/**`, `tools/validation/workspace-composition/**`; адресные guard/lease corrections в `tools/validation/ui-parity/CompletedDialogStandGuard.ps1`, `Test-CompletedDialogStandGuard.ps1`, `Test-CompletedDialogs.ps1`, `Test-CompletedDialogs-Adaptation.ps1`; вызываемые image/combined wrappers разрешено читать, не ослаблять их scenarios. Если реальное имя guard test отличается — менять только существующий одноимённый regression, указать путь в receipt.
- Handoff: `docs/audits/merge-validation-2026-10-07/agent-b-correction-handoff.md`, `agent-b-correction-receipt.json`, небольшой sanitized supplemental findings/manifest; relevant validation README. START-HERE/state/ownership меняет только координатор.

Сборка fresh correction binaries и focused tests после реализации. Прогнать Demo + SqlChild + DemoChildConsistency как регрессию единого child lifecycle, без исторических31-form BEFORE/AFTER матриц. Существующий historical image fixture материализовать только в ignored/TEMP, не коммитить PNG. Source/tool/binary hashes указать. Если tests требуют дополнительных уже существующих validation helpers — читать/использовать без изменения ownership продукта.

Полный suite2220 уже прошёл на00a1dec по отчёту А: НЕ повторять его только для документации/tool hash. Повтор полного набора лишь при доказанном широком изменении общих контрактов, с краткой причиной; иначе focused regression + ранее blocked gates достаточны для данного handoff. Новый результат не выдавать за повтор full suite нового SHA.

## 5. Доставка и приёмка

Единый handoff после обеих corrections: source/base/tested SHA/tree, root cause с evidence, minimal diff/files, build/focused cases/pass/skip, matrix всех mandatory gates (старые reported PASS отдельно от новых), actual normal exits/whole-tree proof, fixture leftovers и ограничения. Подтвердить сохранность canonical/history; не удалять неизвестные partial UNC scopes ради чистоты. Schema/column checks OFF, без DDL/setup/reseed/production, browser/B14 activation/DB pattern changes. Full-size cache default OFF. Raw screenshots/TRX/private logs не коммитить.

Дополнить provenance новым receipt: в историческом A receipt README hash устарел; actual опубликованный README SHA256 `91dd3afee064907ed51b37e00aa4da11a271c242776563fa1caf846f5b6349a3`. Не менять исторические claimed tool/test SHA; дать корректные новые hashes. Если TEMP evidence А недоступны, прямо указать это и создать только нужное fresh affected evidence.

После push проверить remote и ждать review. А не исправляет B scope; его browser GUI допускается только после освобождения общего стенда Б. Координатор проверяет patch, переносит исправления в integration без screenshots, затем А проверяет новый exact integration target по отдельной команде. **Текущие новые ветки и A-IE-01 разрешены пользователем. FAILED merge не принят; исправленный integration всё равно требует отдельной проверки.**
