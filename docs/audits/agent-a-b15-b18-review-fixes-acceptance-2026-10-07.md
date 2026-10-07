# A-B15-B18-R1 — приёмка исправлений, 07.10.2026

**ACCEPTED_SCOPED** для A1518-R1/R2/R3 на опубликованном `2c02b540d599e7bebb695ae05d3bc891da826570`, tree `823b6b27eb00c7557e10ec0a5ddf31f3c70c9847`. Проверены source diff от `b638c76d7ba5a46bbe27aeb747d1c6f476d7c6f2`, новые регрессии, proof code и [handoff](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/2c02b540d599e7bebb695ae05d3bc891da826570/docs/audits/agent-a-b15-b18-review-fixes.md)/[receipt](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/2c02b540d599e7bebb695ae05d3bc891da826570/docs/audits/agent-a-b15-b18-review-fixes.json).

Validated source `0a078c63ca4226a490fce9f1e53a4938929edf71`, tree `30e2b9be87dc57487edb260bf9e5de265cf92c39`. До опубликованного HEAD изменены только два handoff-документа. После main correction `4b47cf4` до validated source исправлены WPF selection и proof; Application/Infrastructure/Core/tests не менялись по отчёту, reviewed diff соответствует этой границе.

| Замечание | Проверка исходников | Решение |
| --- | --- | --- |
| A1518-R1 | CapturedImport и ImportReceipt сохраняются отдельно от selection/refresh; Unknown не разрешает повтор и New Import; Accepted допускает только явное новое действие. Reconcile передаёт исходный capture, default consumer не вызывает save и возвращает Unknown. CleanupFailed сохраняет блокировку | Закрыто для текущего consumer/VM; native B13 recovery/restart остаётся интеграционной обязанностью Б |
| A1518-R2 | Print/fax освобождают capture после NotStarted без CleanupFailed; Unknown удерживает прежний ID, Accepted-print требует Reprint, Accepted-fax не делает повторный вызов. SendReceipt не теряется при refresh. WPF command availability соответствует VM guards | Закрыто |
| A1518-R3 | Producer enqueue/overflow и consumer empty observation согласованы через короткий changesGate; rescan проверяется при каждом проходе drain. Пустая очередь не оставляет непрочитанный флаг без сигнала | Закрыто |

Просмотрены 19 новых регрессионных случаев: R1 — 6, print — 6, fax — 5, watcher — 2. Lost-reply tests считают реальные эффекты fake consumer и проверяют исходный capture; watcher-тест воспроизводит именно overflow после первого yield без последующего события, а также отмену и dispose. Дополнительная WPF-правка явно очищает DataGrid selection перед повторной привязкой равных строк.

По опубликованным результатам исполнителя: **25 PASS / 0 FAIL / 0 SKIP** (19 новых + 6 delivery-owner), focused format/verify, две сборки 0 warnings/errors, три затронутых GUI-сценария, 3/3 окна закрыты, native exit 0, forced cleanup false. Guard438ee53 неизменён, Local lease возвращён, inventory readable/reusable и пуст. Первые GUI failures сохранены; последующий успешный запуск привязан к validated source/binaries.

Координатор самостоятельно Windows/.NET/GUI не запускал: в доступной среде нет dotnet/Windows. Приёмка опирается на review исходников и опубликованные receipts исполнителя, не на независимый runtime proof. Новых блокирующих замечаний в diff исправлений не найдено.

## Границы и передача

- Это не Completed B15–B18, не real EWS/UDC/printer/scanner/fax acceptance и не приёмка ещё не собранной общей версии.
- Б должен подключить additive `IAcquisitionSaveConsumer.ReconcileAsync` к исходному B13 operation/recovery, включая восстановление после закрытия окна/рестарта; default Unknown и VM-local capture не дают restart idempotency. Не создавать второй save store. При CleanupFailed нужны retry/close drain у исходного владельца.
- Б продолжает B13/B14 и локальный merge **именно `2c02b540d599e7bebb695ae05d3bc891da826570`** с wiring и целевыми проверками стыков. Ранее слитую историю не переписывать. Не тянуть движущийся A HEAD вместо зафиксированного продуктового результата.
- А теперь ACTIVE **A-IMG-PERF-01 — Document Image Editor Performance Boost Audit** по [заданию](../tasks/agent-a-document-image-editor-performance-boost-audit.md). Аудит в существующей A-ветке, новые файлы отчёта/измерений; существующий product/editor/worker/shared code read-only. Б сохраняет владение своими файлами.
