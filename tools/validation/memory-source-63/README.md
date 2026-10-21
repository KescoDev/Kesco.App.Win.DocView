# Проверки снимков исходников

Все сборки — Release с `-p:DocViewTiffBackend=Native`, без публикации дистрибутива.
Корпуса в Git не копируются. Рабочие артефакты — вне checkout, без source bytes.

`WindowBenchmark` — одинаковый actual main + Ctrl+W workload для baseline511691af,
reviewed46e2c908 и final. Сборка с `-p:MemoryProofRoot=<checkout>` задаёт код продукта,
`-o <unique-output>` изолирует бинарники. Собирать версии последовательно: общий obj
helper не предназначен для параллельных сборок с разными references.

`Invoke-WindowBenchmark.ps1 -Executable <helper> -Worker <worker> -ArchiveRoot <root>
-Format PDF -Pages 1000 -OutputFile <json>` ограничивает собственный процесс55сек.
ArchiveRoot содержит `0000/00000001.pdf` либо TIFF; используются existing hardlinks.
Метаданные синтетические, уведомления направлены только в fake outbox, SQL/SMTP
Main defaults to Maximized (Width1200/Height800 do not override WindowState); child1000x700. ActualWindows records observed geometry. Quality/thumbnails/ROI remain enabled.
Измеряется Frame-ready на UI thread, а не показ пикселей монитором.

Обычный режим явно выбирает страницу1 после Ctrl+W в каждой версии — baseline
может требовать восстановления отменённого первого кадра. Счётчик
`ExplicitPageSelectionRecoveredFrame` сохраняется; это не natural-open proof.
`DOCVIEW_A62_NATURAL_OPEN=1` отключает восстановление. Для controlled mismatch
задаются `DOCVIEW_A63_DECLARED_PAGES` и `DOCVIEW_A63_DECLARED_BYTES_OFFSET`.
Для baseline/performance оба значения отсутствуют. Бюджеты снимаются из окружения
процесса: ordinary default proof не использует большие env overrides.

`HeavyProbe` принимает `worker tiff pdf output-json`. По reflection вызывает
реальный admission API, проверяет отсутствие env overrides, два больших источника,
удерживаемую старую generation плюс новую, последний release, cancellation и
малый явно заданный отказ. Не декодирует mega8. Супервизор запускает отдельный
процесс с55сек deadline и cleanup только своего PID. Это проверка механизма
admission, actual main/Ctrl+W проверяются отдельно через WindowBenchmark.

MemorySample сохраняет private/working set parent и только owned renderer workers,
source reservation и system commit до/после admission/двух окон/закрытия. Shared
страницы не суммируются с private или working sets. Значения commit всей системы
могут меняться из-за других процессов; это не точная атрибуция расхода памяти.

Сбор обезличенных результатов:

```powershell
python tools/validation/memory-source-63/collect_results.py `
  --artifacts C:/docView_migration/artifacts `
  --tests tests/DocView.Tests/TestResults `
  --output docs/audits/agent-a-memory-source-fixes-63-2026-10-20
```

Сборщик проверяет controls и pixel digests пар, удаляет digests из выводимых JSON,
не читает документы/bitmap bytes. Полные trace остаются приватными артефактами.
Старые серии A62 не заменяются новыми. Не называть OS cache доказанно холодным.

## Selector and dispatcher diagnostics

`DOCVIEW_A63_ORIGINAL_PACING=1` omits MemorySample. `DOCVIEW_A63_NORMAL_GEOMETRY=1`
explicitly makes main WindowState.Normal; default retains historical Maximized.
`DOCVIEW_A63_REPEAT_NAV=1` adds eight bounded alternating main/child hops AFTER the
original sequence. `DOCVIEW_A63_SETTLE=1` adds ContextIdle only after these extra
hops: it does not wait for asynchronous thumbnails/ROI or measure paint latency.
`DOCVIEW_A63_CHECK_PROJECTION=1` additionally checks the displayed frame after the
sentinel; leave off for the clean performance series.

`DOCVIEW_A63_CHECK_SELECTOR=1` runs finite WPF checks for draft/Enter/dropdown,
binding, latest frame and nested dispatcher pump. Dropdown input needs actual
focus, as in user interaction. `DOCVIEW_A63_SUBSCRIBER_TRACE=1` enables Trace logs
(and per-subscriber phases in the instrumented dfe checkout).
`DOCVIEW_A63_DISPATCHER_TRACE=1` logs dispatcher operations above5ms. Both are off
in final performance series. `DOCVIEW_A63_SELECTOR_PROBE=1` separately measures
12 Select(0,0)/SelectAll pairs; `DOCVIEW_A63_PROBE_FOCUS=main|child|text` controls
focus. This is a diagnostic workload, not a performance sample.

For owned EventPipe launch, `DOCVIEW_A63_CLEAR_CHILD_DIAGNOSTICS=1` clears only
process-local DOTNET_DiagnosticPorts after the parent resumes, before spawning
workers. Otherwise tool-injected suspend can reach workers. Never change global
environment settings. Use the bounded wrapper rather than a profiler for normal
timings. After changing MemoryProofRoot, perform full restore/build into a unique
output; do not reuse a helper-only --no-restore build across reference versions.

Findings and limits: [R63-02 report](../../../docs/audits/agent-a-memory-source-fixes-63-2026-10-20/r63-02-report.md).

Final source/testing pin and all 15 comparable rows: [R63-02 final report](../../../docs/audits/agent-a-memory-source-fixes-63-2026-10-20/r63-02-final-report.md). Background supersession uses an explicit optional port with a maximum 50 ms post-flush drain; owner/source/deadline cancellation remains hard.
