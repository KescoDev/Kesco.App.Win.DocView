# Проверка перед объединением — 08.10.2026

Решение: **CHANGES_REQUESTED / MERGE_HELD**. Пользователь разрешил merge при отсутствии ошибок. В опубликованных результатах обнаружены незакрытые ошибки, поэтому продуктовые ветки в integration сейчас не объединяются. Проверка остановлена на блокирующих замечаниях; это не полная приёмка остального B13–B18 diff.

Точные просмотренные вершины: А `39393e47112bf3939097eb03508e30407c0de1ab`, Б `7d1dddd2e0ba2ce3c5853a6e5c6d2c41c760acd1`, integration `2fd57c3da9f7158a7a038f6d8756425f50e18e8c`. B handoff указывает product source `f20b28e58f10d48bf1b7e8eb2845d31354975fd9` и merge принятого А `2c02b540d599e7bebb695ae05d3bc891da826570` через `f77fcacf36f566853af4008391eb2218b2a67ced`. Новый А — аудит, не исправление product.

## Замечания

| ID | Приоритет | Наблюдение и проверка | Решение |
| --- | --- | --- | --- |
| M08-R1 | P1 | А воспроизвёл пустой кадр после rapid navigation в OFF и ON. В обеих свежих ветках EditorViewportLoadCoordinator.cs имеет одинаковый blob `243726045b12ee6ecf83e5a31b6880e471b3f304`. NeedsWork сравнивает attemptedPage с desired.Page; NavigateTo очищает renderedPage через InvalidateRenderedPage. Возврат к ранее загруженной A после отменённой B может быть признан выполненным без кадра. | Б исправляет учёт завершённого кадра/нового navigation intent и проверяет A→B→A, без авто-Refresh loop. Блокирует текущий merge. |
| M08-R2 | P2 | B handoff явно оставляет recovery стык: SingleFileAcquisitionSaveConsumer.Map возвращает доказанный B13 NotStarted после recovery/cleanup, но DeliveryCoordinator.ReconcileAsync принимает только Accepted; AcquisitionWorkflow вызывает именно этот общий coordinator. DeliveryCoordinator blob `53c9bf4a6901c28be1f24a35817739a3a04b05d2` одинаков в А/Б. Это потеря окончательного результата без повторного эффекта, а не основание выдумать Accepted. | Б получает узкое временное владение A-owned delivery/acquisition seam, исправляет с сохранением идемпотентности и доказательности. Блокирует текущий merge. |
| M08-D1 | P2, diagnosis | А сообщает повторяемый отказ source preparation PDF877MB/8×192MP под действующим native bound. B SourcePreparationDecoder изменён для held inputs, но InspectPdf по-прежнему держит один PDF document на весь цикл, несмотря на ClosePage. Точная причина отказа и воспроизводимость на финальной B-сборке независимо не доказаны. | Б воспроизводит на своей точной сборке; исправляет native lifetime, если подтверждён дефект, либо документирует действительный предел/причину. Не увеличивать bounds и не переносить size-only geometry shortcut. |

Источники:
- [А: отчёт](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/39393e47112bf3939097eb03508e30407c0de1ab/docs/audits/document-image-editor-performance/report.md), [receipt](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/39393e47112bf3939097eb03508e30407c0de1ab/docs/audits/document-image-editor-performance/receipt.json).
- [Б: handoff](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/7d1dddd2e0ba2ce3c5853a6e5c6d2c41c760acd1/docs/audits/agent-b-b13-b14-handoff.md), [receipt](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/7d1dddd2e0ba2ce3c5853a6e5c6d2c41c760acd1/docs/audits/agent-b-b13-b14-handoff.json), [integration history](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/7d1dddd2e0ba2ce3c5853a6e5c6d2c41c760acd1/docs/audits/agent-b-b13-b18-integration.md).

## Guard и доказательства

Core Guard blobs в обеих ветках точно совпадают с manifest приоритета 438ee53: StandLeaseGuard `8012ceb658a2d445f279dddeae4716f2b10674f1`, CompletedDialogStandGuard `974e976e9e10a3ee3d4c63f3354284cfb416d845`. Менять их для этих исправлений не требуется.

По Б есть успешные focused build/test/GUI receipts; checkpoint counts пересекаются и не суммируются, ранние прогоны не приписываются финальному SHA. А завершил аудит со статусом COMPLETE_WITH_PRODUCT_FAILURES; это полезный результат аудита, не PASS редактора. Его performance experiments не изменили production pipeline. Raw Windows evidence находится на стенде; координатор сделал source/report review, Windows/.NET/GUI здесь не запускал.

Native master/full merge/delete, EWS/UDC/scanner/fax/browser, SQL2008R2 и production acceptance остаются отдельными gates. Не выдавать их за новые регрессии либо закрытые этапы. Оптимизации thumbnails/LZW/cache/GPU этим review не назначаются.

## Дальше

Б выполняет [один correction batch](../tasks/agent-b-pre-merge-corrections-2026-10-08.md) в своей существующей ветке. А ждёт, product/shared файлы не меняет и стенд не занимает. Затем coordinator review исправлений и оставшегося B diff; при отсутствии блокеров — merge с сохранением обеих историй и аудитных файлов А, затем проверка exact объединённого коммита агентом Б. Новые крупные задачи/ветки сейчас не выдаются. Автоматическая координация на момент проверки отключена; она не включалась.
