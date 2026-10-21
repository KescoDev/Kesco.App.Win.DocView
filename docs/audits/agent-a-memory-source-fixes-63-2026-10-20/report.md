# A63 — исправления снимков исходников

Status update2026-10-21: **READY_FOR_COORDINATOR_REVIEW**. R63-02 navigation fixes are complete in the measured scope; see [final R63-02 report](r63-02-final-report.md) and [all final data](r63-02-final-performance.json). R63-01/03/04 retain their existing scope. A61 and live production gates remain separate.

Current integration product pin: **`668e46a6`** (UI `c2c364aa`, background cancellation `668e46a6`), identical to executor source/tests `b52fcb2c`. R63-02 was completed by **Astra medium** as the sole follow-up executor, with independent **Astra high** review. Final combined checks: **214 Native + 214 Managed PASS**, plus an actual maximized PDF natural-open/selector/projection control; see [integration validation](r63-02-integration-validation.md).

## Historical record before the final R63-02 follow-up

Historical summary before the follow-up: Статус: **READY_FOR_COORDINATOR_REVIEW_WITH_OPEN_R63_02**. R63-01/03/04 готовы к приёмке в описанном объёме; R63-02 остаётся OPEN. Работа непосредственно в `codex/docview-rewrite`, база задания `c0a06f2d`, reviewed A62 `46e2c908`. Дистрибутив в этом задании не публиковался.

Окончательные product sources: **`59b7d9a4b66d7dd8da775cbc8b424e9858b3bb45`**. Последующие test-only commits `32d54c94` и `04c04bed` уточняют совместимость и изоляцию outbox; продукт после59b7 не менялся. Helper pin: **`6b1b58df07604d866bda2d02356fc0b9f333a9a7`**. Feature/DIV уточнены; прежние отчёты A62 и серии измерений не переписаны.

## Исполнение и независимое ревью

По указанию пользователя работали три исполнителя **GPT‑6.1 Sol medium** в отдельных detached worktree: compatible read/уведомления, бюджеты/диагностика, PDF/worker timings. Координатором объединения и runtime-проверок был основной агент. Между исполнителями закреплены физические файлы; пересечения подключены точными правками после commits. Проверки общего GUI выполнялись последовательно основным агентом.

Ревьюер **Astra high** проверил исходники независимо, без build/GUI/SQL и чтения protected host. В нескольких раундах найдены и исправлены ранние отказы hydration поворотов/штампов, saved viewport вне actual range, известный диапазон второго окна, гонка двух lookup. Итог по59b7: **подтверждённых незакрытых P0/P1/P2 нет** в проверенном source scope. Это не runtime/production приёмка и не закрытие R63-02.

## R63-01 — восстановлен совместимый просмотр

Причина отказов A62: длина сверялась с DB до копирования, а коррекция числа страниц допускалась только без snapshot. Возвращено однократное чтение фактического opened handle: actual bytes используются для резерва и snapshot, реальная структура — для navigation count. Decode retry выполняется из той же секции. Коррекции ограничены generation/copy и исходными учётными фактами; observed request и решение о диапазоне читаются атомарно. Уведомление идёт через существующий outbox из реальных RenderAsync/RenderThumbnailAsync, без обновления БД. Ошибка уведомления не блокирует просмотр, конечные повторения/дедупликация/отмена сохранены.

При hydration sparse rotations/stamps снят только запрет на страницы выше advisory DB count; абсолютный предел, правильность углов и image identity сохраняются. Для сохранённой позиции за концом файла decoder сначала сообщает actual count. `ArchivePageRangeCorrectionException` запускает один повтор через каталог на последней физической странице. PageIndex, requested index, stored/view rotation, overlays, cache keys и SourceGeometry согласованы. Коррекция работает и при уже известном диапазоне общей сессии. Молчаливой подмены geometry у запрошенной страницы нет.

Проверки: TIFF/PDF, DB count меньше/больше, неверный размер отдельно/вместе, последняя страница, thumbnail-first, cache OFF/ON, повтор одного stale запроса, catalog/revalidate guards, реальный SQL-adapter sparse rotation и stamp composer. Новый actual-worker UI тест сохраняет page5 в семистраничном документе, заменяет источник трёхстраничным при неизменных DB7, выполняет explicit refresh и получает page2/geometry2; дальше оригинал удалён и navigation не увеличивает SQL/source counters. Отрицательные cases сохраняют wrong format, short read, private strict range и подтверждённую invalidation. Legacy читает physical count из PDF reader/TIFF decoder; это восстановление прежнего read-контракта, не новое разрешение записи.

**6 isolated actual main + Ctrl+W прогонов** final: естественное открытие TIFF1000/PDF1000 и для каждого DB pages1/1007 плюс ошибочный размер. Все PASS без принудительного восстановления page1. Одна загрузка снимка, reserve после закрытия0; fake notices действительно получены для mismatch. См. [gui.json](gui.json).

## R63-03 — стандартный профиль больших исходников

Defaults теперь **1024 МиБ single / 2048 МиБ total**, единая точка `SourceSnapshotOptions` / `SourceSnapshotBudget.Shared`. Env overrides остаются; учёт по actual length до allocation/copy, включая параллельные загрузки и удерживаемые старые generation. Allocation/commit error возвращает резерв и даёт понятный отказ с файлом, размером, лимитами, занято/доступно и действием. Нехватка логического бюджета не называется нехваткой физической RAM. Активные секции не вытесняются, дискового source spill/постраничного сетевого fallback нет.

Без env overrides actual GUI открывает **583949642-байтовый TIFF1000**, main/Ctrl+W разделяют одну секцию. Отдельный HeavyProbe через реальный admission API держит TIFF584МБ + PDF877МБ, затем старую TIFF generation с активным borrow и новую generation. **Peak=2045237296 Б (1950,5 МиБ)**, successful opens3, copied bytes2045237296, retirement3/final release3, после закрытия reserve0. Малый явный бюджет отказывает до чтения содержимого, отмена проверена отдельно. Это проверка admission нескольких источников/поколений; mega8 full render не выполнялся. Источники не копировались в Git. [heavy-memory.json](heavy-memory.json).

## R63-04 — проверяемые bytes и lifetime

Startup пишет build/version, actual byte limits и источник настроек. Расширен существующий `Source snapshot admitted`: route ArchiveViewer, image/generation, actual/copy bytes, successful ready opens, expected bytes, admission time, reserved/peak. Worker считает copied bytes после успешного destination.Write. Неподтверждённые байты при падении reader не выдаются за измеренное значение. Retirement владельца и final release последнего borrow — разные события; дополнительный дублирующий retirement удалён.

Как проверить обычный запуск: идентифицировать build и `Compressed source snapshot configuration`; затем для image/generation найти `Source snapshot admitted`, где SourceBytes=CopiedBytes и opens1. После закрытия найти `Source snapshot final release` с уменьшенным reserved; одного retired недостаточно. Бюджет — сжатый source, не private memory процесса. Pixel/native buffers/cache отдельно; общий source нельзя повторно суммировать в working set двух процессов. Покрыт archive viewer; editor staging/external file/save сохраняют отдельные контракты. Старый пользовательский запуск по одному графику памяти не идентифицирован; последняя поставка A62 не заменялась этим заданием.

Actual TIFF1000, без env overrides, значения МиБ:

| Стадия | Parent private / working set | Owned worker private / working set | Shared source, один раз | System commit |
|---|---:|---:|---:|---:|
| До admission | 56,6 / 135,7 | нет | 0 | 18177,2 |
| После admission | 87,2 / 181,3 | 25,5 / 48,7 | 556,9 | 18716,4 |
| Main + Ctrl+W | 121,9 / 218,2 | 42,2 / 69,0 | 556,9 | 18769,0 |
| После close/registry drain | 134,2 / 230,0 | нет | 0 | 18176,3 |

Последняя строка снята до выхода helper, без принудительного GC: retained WPF objects/ожидающие GC пиксели могут держать private/working set. Она не доказывает утечку source или освобождение всей памяти приложения. System commit глобален и меняется из-за других процессов. Полные samples — gui.json/heavy-memory.json. Windows pagefile/dumps не отключались; физически locked RAM не обещается. Прикладных TIFF/PDF source-cache файлов новый маршрут не создаёт; глобальная трасса ФС не проводилась.

## R63-02 — OPEN: старый PDF spike не воспроизведён

Final update2026-10-21: [R63-02 closure report](r63-02-final-report.md) covers both the UI spike and the recurring background-cancellation restart cost. The earlier OPEN rationale and original measurements below remain historical evidence.

Исторические A62 серии: медленные child UI114–145мс при renderer8–10мс, reused PDF document; основная задержка была вне renderer, а не доказанно в PDFium/mapping. Добавлены Debug timings: UI setup/provider/lane/apply, renderer gate/start+duplicate/send/header/pixels/cancel, source view/validation/worker total, PDF document/page/raster и callback copies. Native handle остаётся последовательным, качество и thumbnails/ROI включены, cache OFF.

Новая сопоставимая серия: **5 interleaved прогонов каждой из трёх версий**, один helper/workload, обычные apphost workers из соответствующего checkout. Перед timed batch сборки/тесты завершены; OS cache не контролировался. Явный выбор page1 выполнялся во всех трёх версиях; recovery counts сохранены, baseline natural-open успешным не объявляется. Кадры всех трёх версий совпали. Измеряется UI-thread Frame-ready, не paint latency.

Медианы, мс:

| Версия | Initial | Second window | Main last | Child random | Main return | Close |
|---|---:|---:|---:|---:|---:|---:|
| До A62,511691af | 771,09 | 322,54 | 59,71 | 34,78 | 149,07 | 285,32 |
| A62,46e2c908 | 1161,23 | 355,17 | 49,42 | 28,12 | 51,47 | 293,52 |
| Final59b7 | 1130,28 | 368,93 | 46,30 | 21,66 | 125,97 | 225,77 |

Среднее/min/max/stddev и исходные обезличенные серии — [performance.json](performance.json), paired-*.json. Final child samples:21,66/58,94/18,62/22,52/20,98. Разброс и задержки других операций не скрыты: first open дороже из-за полного admission, second window медленнее baseline, return медленнее reviewed A62. «Все операции ускорены» не утверждается.

Для final child медианы: setup4,70мс, provider11,16, UI apply3,83, renderer gate0,0009, source view0,0237, validation0,0162, worker render5,57. Интервалы включают/перекрывают друг друга, суммировать их нельзя. Callback bytes — копии из снимка в PDFium, не source file reads. [pdf-phases.json](pdf-phases.json).

В reviewed A62 тоже нет прежних124,9мс, поэтому **причина исторического всплеска не доказана, причинное исправление не заявляется**. Следующий конкретный шаг: воспроизвести исходную задержку при том же оконном/foreground/thumbnail состоянии и одновременно снять ETW/EventPipe GC + WPF layout/dispatcher; сопоставить с готовыми request/generation timings. Без такого воспроизведения не менять PDF/очередь предположительно. Этот пункт остаётся OPEN независимо от хорошей final медианы.

## Проверки, ограничения, сохранность

На финальном source-коде: **188 Native +188 Managed PASS**, 0 failures/skips; отдельно Native4 architecture +1 isolated compatibility recheck PASS. Native-only guards внутри Managed cases не доказывают одинаковые Native recovery capabilities. Новые targeted suites и counters — [tests.json](tests.json). Независимые прогоны исполнителей дополняют, но не заменяют combined checks.

Для первой successful compatibility проверки обнаружен старый test factory с registry outbox: он создал4 synthetic pending notices. SMTP host/support address в реестре отсутствуют, отправки не было. Ровно4 собственных pending fixture records проверены и удалены, factory изолирован fake outbox, повторный тест прошёл; [test-isolation.json](test-isolation.json). Остальные уведомления тестируются fake transport/outbox; реальные production SQL writes/SMTP/печать/сканирование не выполнялись.

Навигационные SQL/source counters0 после admission подтверждены synthetic adapters и real worker, не production SQL/SMB trace. Source fidelity, base-only thumbnails, повороты/штампы/формы, cacheOFFdefault сохранены. Остаются отдельными OPEN: live domain/SMB/SQL acceptance, A61 menu gaps, невозможность доказать same-size replica version без достаточного byte-bound контракта. Нет межконтекстной дедупликации, OS policy changes и миграции private editor staging.

Protected host не читался/не менялся/не хешировался: Git metadata blob `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. Пользовательские root untracked host/merge-only-09 и оба stash сохранены. VM около19,5ГиБ RAM; перед большими пробами было около4,5ГиБ свободно, диск около37ГиБ. Собственные окна/процессы конечны и очищены, стенд освобождён.

## Воспроизведение

```powershell
$filter='FullyQualifiedName~SourceSnapshotTests|FullyQualifiedName~ImageDisplay59Tests|FullyQualifiedName~ArchivePageCountMismatch60Tests|FullyQualifiedName~ArchiveMetadataDisplay60Tests|FullyQualifiedName~ArchiveSnapshotCompatibility63Tests|FullyQualifiedName~ArchiveSavedViewport63Tests|FullyQualifiedName~SnapshotPageRange63Tests|FullyQualifiedName~PdfTiming63Tests|FullyQualifiedName~DocumentSession|FullyQualifiedName~ProcessRendererTests|FullyQualifiedName~DocumentFullPageCacheTests|FullyQualifiedName~DocumentViewerContentTests|FullyQualifiedName~UnusualDocumentReadTests|FullyQualifiedName~TiffRgbCoverageTests|FullyQualifiedName~PdfPipeline57Tests'
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release -p:DocViewTiffBackend=Native --filter $filter --logger 'trx;LogFileName=a63-final-native.trx'
# Дополнительно тот же filter с DocViewTiffBackend=Managed.
```

Helpers/сбор metadata-only evidence: [README](../../../tools/validation/memory-source-63/README.md). Локальные первичные артефакты `C:\docView_migration\artifacts\a63-*`, TRX — tests/DocView.Tests/TestResults. После ordinary push — остановка на coordinator review, без публикации поставки.
