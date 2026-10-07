# A-B15-B18-R1 — исправления review перед аудитом редактора

**ACTIVE, агент А**, ветка `codex/agent-a-b15-b18`. Это продолжение A-B15-B18-01. [Review с путями и сценариями](../audits/agent-a-b15-b18-coordinator-review-2026-10-07.md) является точным перечнем замечаний. Проверенный исходник: `b7fa8e16b5310b1e93c08ffb1fddd6946efac28e`.

1. Получить новые указания обычным fetch/merge своей ветки. Сохранить незакоммиченную/чужую/untracked работу; не reset/clean/force. Не импортировать текущую разработку Б целиком.
2. Закрыть **A1518-R1**: стабильный импортный intent, запрет второго save при Unknown/неявном Accepted-repeat, сохранение исходного target/файлов и пути recovery. Не создавать второй save store, не менять B13 API самостоятельно. Если нужен producer seam — точный additive integration-request Б; независимую consumer/VM защиту закончить сейчас.
3. Закрыть **A1518-R2**: исправляемый NotStarted в print/fax, сохранение single-send/Unknown/reconciliation и явного Reprint. Проверять и начальную валидацию, и отказ подготовки/прав. Кнопки должны соответствовать состоянию, а VM защищать инварианты независимо от UI.
4. Закрыть **A1518-R3**: overflow во время drain без потерянного пробуждения; bounded queue/coalescing, cancellation и shutdown. Никакого polling, увеличения очереди вместо исправления или unbounded queues.
5. После связной реализации добавить регрессии из review. Запустить только относящиеся к изменениям unit/VM/adapter tests; GUI — короткие сценарии исправления ввода и повторного импорта с fake эффектом/потерей ответа. Не повторять полный suite, всю B15–B18 матрицу или уже принятый MERGE-VAL-03. Для GUI finite supervisor, тот же Guard, подтверждённое завершение своих процессов и release; общие изменяемые fixtures не занимать параллельно Б.
6. Выполнить focused format/verify и сборку затронутых проектов. Сохранить first failures; не выдавать старые 54 PASS за новые регрессии.
7. Опубликовать `docs/audits/agent-a-b15-b18-review-fixes.md` и `.json`: exact source SHA/tree, каждый finding→fix→test→result, команды/exit codes, remaining gates. При изменении consumer контрактов обновить `docs/features/b15-b18/integration-request.md`. Обычный push только `HEAD:refs/heads/codex/agent-a-b15-b18`.
8. Дождаться coordinator review исправленного результата. Следующее желаемое пользователем задание — **Document Image Editor Performance Boost Audit**; сейчас статус NEXT_AFTER_CORRECTION_REVIEW, не ACTIVE. Не менять imaging/editor/cache до отдельной активации и точного ownership с Б.

Владение сохраняется: А свои Mail/Printing/Acquisition/Fax файлы, их tests/proof tools и handoff; Б B13/B14, существующий editor/artifact/worker, shared composition/project, Guard, registry/DIV. Координационные документы сам А не редактирует. Реальные отправки/звонки/оборудование для этих регрессий не нужны.

Б может продолжать независимые B13/B14 и wiring. Если он уже локально слил исходный A результат — не переписывать историю, затем обычным merge добавить точный исправленный SHA. Итоговая интеграционная приёмка включает эти регрессии; старый A handoff пока CHANGES_REQUESTED.
