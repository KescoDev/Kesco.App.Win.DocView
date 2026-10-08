# Проверка перед объединением — 08.10.2026

## Текущий результат после третьего review

M08-R2-WIRING принят scoped на Б `e54544b4e2d8086a968b3417a442cc3b1cdcf96e`; M08-R1/D1 ранее приняты. Product merge `614c81105544afcc5e0be3f496d1f9fed5e5cac0` выполнен по поручению пользователя; [итоговый review/manifest](merge-2026-10-08/coordinator-review.md). Нижние MERGE_HELD/открытые статусы — история предыдущих попыток, не текущий статус.

Новая [SQL baseline](../tasks/local-master-stand-baseline-2026-10-08.md) учтена. Exact merged SHA теперь проверяет **А** по [MERGE-VAL-04](../tasks/agent-a-merge-validation-2026-10-08.md), Б WAIT. Это заменяет прежнее назначение проверки Б.

## Повторный review — 08.10.2026 11:42 МСК

Решение: **CHANGES_REQUESTED / MERGE_HELD**, один оставшийся блокер **M08-R2-WIRING**. Просмотрен B `8e149a0fe2ab654db2d76d1f3857b3ba6025574b`, validated code ancestor `f45a276bb8446b171ce92c3ca2862655c2a6e2c0`; после него только два handoff-файла. A `063c6ff8affdf775dfa8b641787e7721c2a90bdf`, integration `e812b654984b4ab605d9a3c587e37cd8cae74066`. Продуктовый merge не выполнен.

### Принято в ограниченной области

- **M08-R1:** coordinator учитывает фактически опубликованный current page/revision frame; отмена не подавляет последнее намерение, refusal не вызывает spin. Целевые tests и опубликованный WPF proof TIFF/PDF × OFF/ON, A→cancel B→A/rapid navigation, независимые окна/close согласуются с кодом.
- **M08-D1:** InspectPdf закрывает count document и открывает отдельный document на страницу с прежним PdfNativeGeometry.Read и лимитом 512 MiB. По pinned receipt Б exact 877338012-byte PDF: старый worker отказал, исправленный дал Ready для 8 страниц. Geometry/malformed/cancel и owned cleanup отражены в отчёте.
- Сверены все 22 GitBlob из SourceHashes с текущим B tree; расхождений нет. Б сообщает 75 PASS / 0 FAIL / 0 SKIP целевых tests. Это доказательства Б плюс независимый source/report review координатора; Windows/.NET/GUI здесь не запускались. Raw TEMP evidence независимо не перепроверялось.
- Guard438ee53 exact core blobs сохранены. При сравнении product-base A/B конфликтующих изменений не найдено; 31 A-only audit/measurement path должен сохраняться при будущем merge. Это не разрешение merge.

### Оставшийся дефект M08-R2-WIRING — P2

Точный runtime путь:
1. [DemoIncomingDesktop.CreateWindow](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/8e149a0fe2ab654db2d76d1f3857b3ba6025574b/src/DocView.Presentation.Wpf/DocumentSave/DemoIncomingDesktop.cs) передаёт `this` как save consumer в `AcquisitionFeatureFactory.Create`. Этот класс реализует только `ImportAsync` и старый `ReconcileAsync`.
2. [Factory](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/8e149a0fe2ab654db2d76d1f3857b3ba6025574b/src/DocView.Presentation.Wpf/Acquisition/AcquisitionFeatureFactory.cs) без замены передаёт этот объект в workflow.
3. [IAcquisitionSaveConsumer/AcquisitionWorkflow](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/8e149a0fe2ab654db2d76d1f3857b3ba6025574b/src/DocView.Application/Acquisition/AcquisitionWorkflow.cs) используют новые `RecoveryAuthority` и `ReconcileWithEvidenceAsync`; у wrapper срабатывают defaults: null authority и результат старого Reconcile без TerminalEvidence.
4. Настоящий SingleFileAcquisitionSaveConsumer формирует proof корректно, но wrapper через старый Reconcile возвращает лишь Receipt. [DeliveryCoordinator.ReconcileVerifiedAsync](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/8e149a0fe2ab654db2d76d1f3857b3ba6025574b/src/DocView.Application/Mail/DeliveryCoordinator.cs) закономерно отклоняет NotStarted без proof/authority и возвращает Unknown; после reopen сохранённый VerifiedNotStarted также отклоняется с null authority.

Таким образом, исправление работает при прямом подключении concrete consumer в tests, но actual desktop composition его теряет. Пользователь после подтверждённого abort/cleanup не получает разрешения на явное новое действие. Обычные Unknown queries нельзя ослаблять ради обхода.

Б назначен узкий follow-up **B-MERGE-R08-R2-WIRING**: оба новых члена должны пройти через фактический wrapper, со стабильной authority до lazy initialization; composition-level regression, focused build и bounded Windows proof на этом entry point. А WAIT, native production gates не меняются. После handoff — review и условный merge, затем exact merged SHA validation Б.

Источники Б: [отчёт](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/8e149a0fe2ab654db2d76d1f3857b3ba6025574b/docs/audits/agent-b-pre-merge-corrections-2026-10-08.md), [receipt](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/8e149a0fe2ab654db2d76d1f3857b3ba6025574b/docs/audits/agent-b-pre-merge-corrections-2026-10-08.json).

## Исторический первоначальный review (его открытые статусы заменены выше)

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
