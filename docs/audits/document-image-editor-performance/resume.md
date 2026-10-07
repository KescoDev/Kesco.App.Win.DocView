# A-IMG-PERF-01 — подготовка к продолжению после рестарта

Состояние 08.10.2026: агент А, ветка `codex/agent-a-b15-b18`, task HEAD `6ba19f7`, pinned product `2c02b540d599e7bebb695ae05d3bc891da826570`. Пользователь поручил подготовить всё возможное сейчас; RAM VM расширят позднее после рестарта. Задача и её новые cache-ON/runtime gates пока не закрыты. Новые файлы только в двух разрешённых audit/tools roots. Пользовательский root `DocumentEditingHostService.cs` не изменён и не включается в commit.

Private artifact root: `$env:LOCALAPPDATA/Temp/docview-img-perf-ce82781169ee4b4695c9bf9017a01208`. Там pinned git archive `source`, Release worker, corpus8files, manifest, raw JSONL/supervisor/lease/binary hashes, `summary-final`, `prepared-verification.json`, inventory retained trial files. Не очищать этот каталог при рестарте. Все большие изображения и raw артефакты остаются вне Git.

Подготовлено и собрано: единые ON/OFF WPF сценарии, capacity1/3/8 bucket assertions и actual native session checks, ON lifecycle, mutation→ContextIdle stage presenter, runtime/per-run boot/RAM environment receipts, бинарные SHA перед каждым новым run, resumable final pipeline и безопасный export. `Prepare-Validation.ps1` выполняет scoped format/verify/build обоих проектов и syntax check всех своих PowerShell файлов без native/GUI launches. Текущее состояние verification проверяется по hashes source, а не только по старому build status.

Завершённые до рестарта эксперименты и product FAIL сохранены в [отчёте](report.md), [CSV](baseline.csv), [receipt](receipt.json). Важные findings: per-page thumbnail reuse и stable row1vs5 bitmap, gray/range-LZW86frame+27strip fidelity, PDF native-document lifetime, rapid A→B→A attempted/completed bug. `ui-navigation-fix`20bursts PASS — только диагностический single Refresh, не production patch. Alternative libraries deferred пользователем.

После расширения VM:

```powershell
$artifactRoot = Join-Path $env:LOCALAPPDATA 'Temp/docview-img-perf-ce82781169ee4b4695c9bf9017a01208'
& tools/performance/document-image-editor/Invoke-FinalValidation.ps1 -ArtifactRoot $artifactRoot
```

Требуется свободная RAM>=2.5GiB и C:>=10GiB; limits/Guard не ослаблять. Pipeline создаёт новую private epoch и не публикует Git. Native failure останавливает новые стадии и сохраняет первый typed receipt. Неудачные product операции не превращаются в PASS при успешном выходе harness. Данные до и после рестарта имеют раздельный environmental provenance; ON/OFF latency сравнивать только внутри новой пары. Проверить46pixel comparisons, реальные warm native calls ON/OFF, rotate/undo/cancellation/revocation/close assertions, UIWorkMs presenter и normal exits/private files/lease proof.

Для итогового export собрать массив completed старых root directories и новой epoch (её children, имеющие `*-operations.jsonl`/supervisor). Запустить Summarize-Measurement в свежий private summary, затем Export-AuditReceipt с `-FinalValidationDirectory` новой epoch и конкретным правдивым Status. Обновить report новыми цифрами/ограничениями и оставить старые FAIL. В receipt проверить source hashes, per-run binary hashes, current prepared verification, отсутствие raw paths/credential/document contents. Initial binary manifest сохранён отдельно; поздние receipts имеют свои prelaunch hashes.

До завершения: scoped format/verify/build после последних code edits; проверить Git diff scope и неизменность user file SHA `3EBE6FE72D69E16CE8ACE151578C25E84B334C952D39A038AB8C54FDDE48A9AA`. Source/product/shared/Guard/SQL files read-only. Обычный push после полного завершения только `HEAD:refs/heads/codex/agent-a-b15-b18`, без force. GitHub DNS ранее требовал process-local `-c http.curloptResolve=github.com:443:140.82.113.3`; при изменении сетевого состояния проверить доступность. Координационные файлы не редактировать. Для commit использовать identity Postnn/postnn@gmail.com, не менять global Git config.

Автоматическая approval review отклонила recursive cleanup старых failed-trial dirs: `blocked by policy`. Оставлено9файлов≈2.1GB вне Git; точная inventory — в receipt. Принудительные failed trials не объявлять clean success. Последний snapshot Session2 DocView processes0; чужие RDP Session3 процессы не затрагивались.
