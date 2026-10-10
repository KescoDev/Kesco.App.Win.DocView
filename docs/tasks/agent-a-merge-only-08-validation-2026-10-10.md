# MERGE-ONLY-08 — А проверяет объединение пакетов08

**ACTIVE. Ветка codex/docview-rewrite.** Product merge **b35ed189fd7991d36eb6283d4ec27cf24937a6b3**, tree **69eea89de73665b3d4cbab7b4b806f5146832060**. [Приёмка](../audits/merge-08-2026-10-10/coordinator-review.md).
Exact report heads: А 6dce2218e3ffb3bafc84a93977d5291aadd19d9e, Б b4df95ca883a3beb29ac62d4fa9b9401445566ef. Старые A-DESKTOP-08-R1/B-COPY-08-R1 завершены.

## Полномочия и границы

А разрешены ordinary commit/push в integration **только** для причинно подтверждённых ошибок этого merge, необходимого validation harness и отчёта. Это временное исключение из исторических запретов; заканчивается handoff MERGE-ONLY-08. Б ожидает приёмку. Не менять main, tags, legacy, submodules или protected DocumentEditingHostService.cs.
Сохранить local/untracked/experiments; обычный fetch и безопасный switch текущего рабочего каталога. Отдельный worktree только если мешают локальные правки. Никаких reset/clean/force/rebase.
Не реализовывать C08-I1 Fax Program wiring, новые бизнес-функции/renderer/overwrite и прежний backlog под видом merge fixes. Импорт переводов и copy capture уже находятся в merge; не делать повторную реализацию.

## Проверка

1. Зафиксировать checkout SHA/tree и продукт b35ed189fd7991d36eb6283d4ec27cf24937a6b3; если сверху только coordinator docs, подтвердить product unchanged. Один affected Release WPF build и необходимые proof projects с прежним skip-published-workers. Честно указать warnings/errors, exact binary hashes.
2. Проверить взаимодействия изменённых контрактов минимальным существующим набором:
   - FaxCaptionImportTests + OperatorLanguageTests:34 cases и явные EN/ET значения.
   - Copy capture targeted5 и **7 сценариев** tools/validation/copy-capture-r1/Proof на объединённой WPF/Core сборке. А callers должны оставаться совместимыми с Б constructor optional seam/неизменённым ShowCopyAsync; stale-before-capture и changed-after-capture не дают archive write.
   - A desktop integration proof: native menu admission/copy/delete/merge/recovery, imageless form print и signature preference там, где он затрагивает общий код. Можно выполнить existing bounded proof целиком один раз, без повторения всего прежнего reserve.
   - B fax recipient proof на общей сборке: actual owned chooser/fax, Unknown/no-redial/close, теперь EN/ET literals (в старом proof fallback equality сама по себе недостаточна). Это own factory route; отсутствие Program wiring остаётся C08-I1, не ошибка merge.
   - Короткие affected native Aborted recovery regressions, если предыдущие выбранные suites их не покрыли; не делать полный80/103/full suite автоматически.
3. Сопоставить загруженные WPF/Core hashes всех proofs с проверенным общим product. Не выдавать старые binaries агента за merge validation. Не публиковать/переустанавливать worker ради этой проверки; использовать конечные own build/proof paths.
4. Любое падение сначала классифицировать: causal merge regression / existing functional gap / harness / environment. Сохранить первый failure. Исправлять только первое либо необходимый harness; повторять лишь affected proof. Новую бизнес-проблему записать координатору, не расширять scope.
5. Финальные invocations: конечный timeout, unique Local mutex, own PID/birth/session/descendants, pipes drain и наблюдённый exit. Никаких общих RDP/stand locks и чужого cleanup.

Реальные SQL archive mutations/факс/почта/physical printer/UDC/devices/domain/Report endpoints не нужны и не разрешены этой задачей. DS_buh не подключать. Cache/schema checks OFF, original SQL patterns, independent registry-first DS и common diagnostics/log retention/SQL30s сохраняются. Controlled provider counters не выдавать за live acceptance.

## Отчёт и остановка

docs/audits/merge-only-08-2026-10-10/agent-a-report.md и agent-a-report.json:
- exact tested checkout, product SHA/tree, binary hashes;
- commands, named checks/counts, existing warnings, first failures/corrections;
- controlled/external scope, no unapproved side effects, actual own cleanup;
- remaining_merge_defects и статус PASS_MERGE_ONLY либо конкретный blocker.
Если нет product corrections, product остаётся b35ed189fd7991d36eb6283d4ec27cf24937a6b3; documentation-only report не новый tested product. Не суммировать перекрывающиеся test runs как уникальные tests.
После отчёта остановиться для coordinator review. NativeFax main wiring назначается отдельно после PASS, без преждевременной активации.
