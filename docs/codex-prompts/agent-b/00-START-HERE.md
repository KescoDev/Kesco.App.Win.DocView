# Agent B — START HERE

ACTIVE: [B-B13-B14-01](../../tasks/agent-b-b13-b14.md), `codex/agent-b-b13-b14`. MERGE-VAL-03 scoped уже принят; полный suite не назначен.

**[Исправления А приняты](../../audits/agent-a-b15-b18-review-fixes-acceptance-2026-10-07.md).** Для локальной интеграции зафиксирован A SHA `2c02b540d599e7bebb695ae05d3bc891da826570`. Обычным merge включить именно его, сохранить прежнюю историю, применить shared wiring и проверить затронутые B13/B14↔B15–B18 стыки. Не ждать завершения нового аудита А и не заменять этот SHA движущимся A HEAD.

В частности, подключить additive `IAcquisitionSaveConsumer.ReconcileAsync` к исходной B13 operation/recovery authority, включая restart/window reopen, source ownership и cleanup. Default Unknown и VM-local capture не являются native restart recovery. Не создавать второй save store. Остальные native EWS/UDC/printer/scanner/fax gates не объявлять закрытыми.

А сейчас выполняет [A-IMG-PERF-01](../../tasks/agent-a-document-image-editor-performance-boost-audit.md): read-only аудит существующего editor/worker и новые изолированные measurement files. Б сохраняет существующие product/editor/artifact/worker/Guard/shared файлы. Тяжёлые замеры А и нагрузку Б выполнять последовательно, без изменения общего стенда.

[Порядок локального merge и push](../../tasks/parallel-b13-b18-2026-10-07.md) сохраняется с уточнениями этой приёмки. Push только `HEAD:refs/heads/codex/agent-b-b13-b14`; не main/integration/A. Local/untracked сохранять, Guard438ee53 приоритетен, full-page cache OFF. Только целевые проверки и честные native/stand/simulator ограничения.
