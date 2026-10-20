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
не подключаются. Размеры окон1200×800, качество/миниатюры/ROI не отключаются.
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
