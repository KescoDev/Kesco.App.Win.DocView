# Merge08 — исправления приняты, объединённая проверка назначена

**MERGED / VALIDATION_PENDING.** Пользователь 10.10.2026 10:22 МСК поручил проверить завершение и при нормальном результате выполнить merge.

Merge **b35ed189fd7991d36eb6283d4ec27cf24937a6b3**, tree **69eea89de73665b3d4cbab7b4b806f5146832060**.
Родители: integration a6f7b2369403d78894496015f36d29d98318f9dd, А 6dce2218e3ffb3bafc84a93977d5291aadd19d9e, Б b4df95ca883a3beb29ac62d4fa9b9401445566ef. История обоих пакетов и прежние отчёты сохранены; без force/rebase/reset.

## Приёмка corrective handoffs

| Замечание | Результат source review и опубликованных доказательств |
| --- | --- |
| C08-R1 / P1 | CLOSED_SCOPED. ShowCopyAsync синхронно вызывает CaptureArchiveCopy до actor/access await. Immutable snapshot включает view/draft/key/revision/selected stable IDs. После reads проверяются identity, published revision и selection, затем существующий capture без промежуточного await. Старый copy fallback отсутствует; сигнатура ShowCopyAsync сохранена. Последующая sole-consumer проверка остаётся. |
| C08-I2 | CLOSED_SCOPED. А импортировал 17 новых ключей из 20; существующие Назад/Отмена/Лицо сохранены. Единственный EN конфликт Назад→Back сохранён осознанно. Tests сравнивают literal RU/EN/ET, а не Translate с самим собой. |
| C08-I1 | OPEN_PLANNED_FUNCTIONAL_INTEGRATION. Main Program ещё не передаёт Fax recipients/language. Это известный следующий функциональный шаг, не merge defect; в MERGE-ONLY-08 его реализовывать нельзя. |

А product **98855b6f785cc7320e4622f2f8b477110114d053**, tree **d3dc81209b59adccb8e738786b331e153b6af799**; [report](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/6dce2218e3ffb3bafc84a93977d5291aadd19d9e/docs/audits/agent-a-desktop-r1-2026-10-10/report.md).
Б product **70b7c35d2eb237829d17fcc51e03cbb46c8a638b**, tree **28eb6985bb0fc8d2c92ed0ad73cc5520f1fb36c5**; [report](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/b4df95ca883a3beb29ac62d4fa9b9401445566ef/docs/audits/agent-b-copy-capture-r1-2026-10-10/report.md).
Оба product tree проверены через Git objects; после product commits только documentation changes.

А сообщает 34 разных passed tests (20 caption rows с 60 literal assertions +14 language regressions), WPF0warnings/errors, private receipts/TRX hashes. Координатор не читал private TEMP оригиналы.
Б опубликованный TRX:5 passed/0failed/0skipped. Actual production entry proof:7 distinct scenarios, все Correct=true. Old first-causal receipt захватил revision1 вместо0 и один controlled write; final stale-during-access/actor/selection и cancel —0 captures/preparation/writes. Positive all/subset — исходные pages и captured target. ChangeAfterCapture — sole consumer Conflict/0writes. Это реальный ShowCopyAsync/ShowOwnedAsync и registry/owner/preparation с controlled provider seams, а не реальные SQL/device effects. Internal seam default null, Program его не подключает. Final loaded WPF hash совпадает с report. Source-changing B build сохраняет прежние6warnings; final incremental0 не выдаётся за clean rebuild.

## Проверка дерева merge

Относительно integration до merge: А50 файлов (28 src), Б102 (20 src), пересечений0. Все **2699** leaf entries итогового дерева (path/mode/type/blob SHA) сравнили с точным объединением baseline+A+B; совпадение полное. Protected DocumentEditingHostService.cs, legacy/submodule refs и прочие нетронутые файлы сохранены. Никаких дополнительных product edits координатора.

Координатор проверил source/handoff/history/tree и опубликованные receipts; **Windows/WPF/SQL самостоятельно не запускал**. Merge не равен runtime acceptance. Общий сборочный результат и actual affected routes ещё должны быть проверены на точном merge.

## Следующий шаг

А ACTIVE [MERGE-ONLY-08](../../tasks/agent-a-merge-only-08-validation-2026-10-10.md) в **codex/docview-rewrite**. Только причинно доказанные merge corrections, необходимые affected checks и report. Б WAIT_MERGE_ONLY_08, прежние пакеты/исправления не продолжает. В прежних agent ветках опубликованы переходные инструкции; их product histories не меняются.

После scoped PASS/0remaining merge defects — отдельное функциональное назначение по C08-I1 и прочим согласованным остаткам. ADR0007/HTML решения, live domain/devices/report/fax/EWS и новая публикация не разрешаются этой проверкой.
