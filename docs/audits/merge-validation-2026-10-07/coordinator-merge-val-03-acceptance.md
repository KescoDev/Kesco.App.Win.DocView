# MERGE-VAL-03 — проверка координатора

## Решение

**ACCEPTED_SCOPED.** Результат агента Б принят только для области изменений merge `e83cb9abffdc8103ef4ddd39bf558238281129d5` (tree `34752a7af1c712e7219aae8be5b126b829325e8e`) относительно `b1224940733146cb166a91cbbe311966d37605de`.

Проверены опубликованные [отчёт](agent-b-merged-guard-validation.md) и [receipt](agent-b-merged-guard-validation.json). Receipt фиксирует exact TestedSha/tree, отдельные хеши binaries/tools/evidence и отсутствие product/tool edits в проверяемом запуске.

## Принятые доказательства

- Guard manifest совпадает с merge: `CompletedDialogStandGuard.ps1` blob `974e976e9e10a3ee3d4c63f3354284cfb416d845`, `StandLeaseGuard.ps1` blob `8012ceb658a2d445f279dddeae4716f2b10674f1`; пять конфликтовавших overlap-файлов соответствуют выбранной версии Б.
- Release-сборки затронутых WPF/LegacyHost/proof/test проектов и Debug UIAutomation: 0 ошибок, 0 предупреждений.
- Целевой фильтр: 55 PASS, 0 FAIL, 0 SKIP. Отдельно: session guard 62, lease 17, completed-dialog guard 19, owned-process 11, native shutdown 5, DemoChildConsistency 1, NativeTextReachability 2, LegacyHost 8 и controlled runtime 1 — PASS.
- Shutdown и consistency завершились с native exit 0, whole-tree/retained-subset proof, drained pipes и без forced cleanup. Local lease возвращён; SQL/archive/fixture setup не использовались.
- Проверка pin LF/CRLF и отказ изменённому Guard прошли. Приоритет `438ee5392d9394294ae77020039fe8a1b55f81d8` сохранён.

## Ограничения

Приёмка не распространяется на FullTests/unfiltered suite, историческую матрицу форм, полный local/UNC imaging/save/delete и LostSave/LostDelete. Real Legacy navigation, resource boundary, IWA и production acceptance остаются неподтверждёнными. Controlled IE POC не объявляется готовым production adapter.

## Следующий шаг

А продолжает единый пакет B15–B18 в `codex/agent-a-b15-b18`. Б продолжает единый пакет B13–B14 в `codex/agent-b-b13-b14` и после handoff А выполняет локальный merge и проверку стыков по действующему ownership. Нового ожидания между подэтапами нет.
