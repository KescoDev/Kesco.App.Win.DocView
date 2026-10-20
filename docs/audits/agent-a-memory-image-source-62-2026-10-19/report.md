# A62: снимок исходника в памяти

Статус: **READY_FOR_COORDINATOR_REVIEW_SCOPED**. База `511691af`, основная реализация `dfe308155c203fe637a5e64188318820c3ef56d9`; окончательные product/helper pins — [validation.json](validation.json). Полная доменная приёмка не заявляется. Поставка не публиковалась.

## Реализация

Архивный TIFF/PDF однократно читается в анонимную секцию памяти Windows без прикладного backing file, временной копии документа или source-cache на диске. Системные pagefile/hibernation/dumps не отключаются: физическое пребывание всех байтов в RAM не гарантируется.

`SourceSnapshot.LoadFromWorkerAsync` запускает отдельный reader: открывает источник с FileShare.Read, сообщает длину; родитель резервирует бюджет и выделяет секцию. Reader получает write-only handle и копирует файл буфером 64 КиБ. После проверки длины/EOF он закрывает исходник и завершается; только затем снимок публикуется. Основной процесс не выполняет сетевой File.Open. Максимум два admission одновременно, deadline 60 с, cleanup 5 с. При неподтверждённом exit reader резерв и слот остаются до подтверждённого завершения.

Декодеру передаётся дублированный read-only handle, размер и generation. В JSON нет полного файла/Base64, секция не имеет публичного имени. Путь виртуальный `docview-memory://...`; старый worker без подтверждения generation отвергается. Активные requests удерживают borrows; при неподтверждённом decoder exit borrow сохраняется до реального завершения.

`DocumentSessionRegistry` объединяет окна одного read context/document, `RetainDisplayImage` удерживает выбранное изображение до ухода последнего потребителя. Отмена ожидания страницы не отменяет общую загрузку. Закрытие первого окна сохраняет второе; последний потребитель освобождает источник. Worker crash/restart использует тот же снимок. Explicit refresh/invalidation создаёт новую generation; поздние кадры отвергаются.

Разные контексты независимо авторизуются и загружаются: межконтекстного объединения байтов нет, возможны отдельные копии в пределах общего бюджета. Overlay-only invalidation также может создать новое поколение и перечитать источник.

## Бюджеты и кодеки

Default **512 МиБ total / 256 МиБ single**, резерв до выделения/чтения. Настройки `DOCVIEW_SOURCE_SNAPSHOT_TOTAL_MIB` / `DOCVIEW_SOURCE_SNAPSHOT_FILE_MIB` проверяются при старте: total до 8 ГиБ, single не больше total и int.MaxValue. Превышение — явный отказ без возврата к постраничному дисковому чтению. Пиксели, миниатюры, кодеки и FullPageCache учитываются отдельно. Default FullPageCache OFF сохранён, ON проверен отдельно.

Native TIFF — основной backend. Bounded индекс сырых IFD links поддерживает оба порядка байтов, не разбирает повреждённые теги посторонних страниц; codec выбирает нужный offset через SetSubDirectory. Classic TIFF/BigTIFF guards одинаковы у file/snapshot. Wang/compatibility читают тот же снимок.

PDFium сохраняет один read-only parsed document по generation через custom FILEACCESS; callback привязывается только на последовательный request и не удерживает карту между запросами. Изменяющие PDF rendition операции используют отдельный документ.

Покрыт архивный read/display: main, Ctrl+W, страницы, холодные миниатюры, rotation, resize/ROI, FullPageCache validation. Editor private staging/journal/held-source/preparation и save/output остаются прежними файловыми маршрутами. RAM-снимок не заменяет fresh write preflight и не разрешает сохранять белые recovery-полосы как исходные данные.

Известное несовпадение размера/числа страниц теперь отвергается; прежняя автоматическая коррекция метаданных для snapshot route не применяется. **OPEN:** одинаковые размер/число страниц не доказывают физическую версию удалённой реплики. В DB-контракте нет привязанного к bytes hash/version; GUID и timestamp такого доказательства не дают. Schema/column checks не добавлялись.

## Проверки

- На окончательном product pin `a5e2e121`: **142 Native + 142 Managed PASS**, 0 failures/skips. С отдельными архитектурными проверками — **146 Native unique / 142 Managed unique**. Финальный actual-window helper собран Native Release. Остались существующие предупреждения nullable/platform/analyzers; сборки завершились без ошибок.
- Native/Managed focused suites и архитектурные проверки: точные счётчики в [tests.json](tests.json). Native-only assertions внутри условных Managed cases не выполняются; Managed PASS не доказывает все Native recovery возможности.
- 4 actual main + Ctrl+W GUI прогона: TIFF/PDF × FullPageCache OFF/ON, по 7 assertions. После admission оригинал удалён, проверены независимая навигация и закрытие окон. Source opens=1, reserve после закрытия=0, стенд освобождён: [gui.json](gui.json).
- **49 файлов / 537 страниц / 1123 проверки / 33 восстановленные страницы**: совпали пиксели, геометрия, слои, warnings file/snapshot, SHA оригиналов не изменился. Это сравнение двух маршрутов текущего renderer, не независимая legacy-приёмка: [parity.json](parity.json).
- Source tests покрывают shared cancellation, readonly handles, original delete, budgets/access errors, partial read/EOF/crash, timeout, close during read, invalidation/late completion, decoder restart, deferred cleanup, old worker, TIFF endian/damaged later IFD, PDF mutation isolation. Source-cache files в owned fixture directory не создавались; глобальная трасса ФС не проводилась.
- Default budgets отказывают mega TIFF 458490818 Б, mega PDF 877338012 Б и scan1000 TIFF 583949642 Б до чтения содержимого. Явные 1536/1024 МиБ допускают каждый за одно полное чтение, reserve после release=0. **Mega8 full-page decode NOT_RUN**: это admission proof, [limits.json](limits.json).
- Перелистывание/rotation/thumbs/ROI в synthetic adapters не увеличивает SQL/read counters. Production SQL trace/live SMB/domain не проверялись. Нет production SQL writes, реальных SMTP/печати/сканирования.

## Пять повторов до/после

Native Release: 24 операции × 5 повторов × 4 документа × 2 версии, **480 пар кадров совпали**. Профиль процесса явно 1536/1024 МиБ, default продукта не менялся. ОС-кеш не контролировался; cold/network показатели не заявляются. Среднее, медиана, min/max/stddev и память — [benchmarks.json](benchmarks.json), обезличенные серии рядом.

| Документ | Первое открытие, медиана мс до → после | Следующие 23 операции, сумма медиана мс до → после |
|---|---:|---:|
| TIFF 100 страниц, 40.7 МБ | 480.2 → 660.9 | 1808.2 → 1855.2 (+2.6%) |
| PDF 342 страницы, 10.3 МБ | 421.2 → 571.4 | 2903.8 → 2770.9 (−4.6%) |
| TIFF 1000 страниц, 583.9 МБ | 316.6 → 897.4 | 856.0 → 802.0 (−6.3%) |
| PDF 1000 страниц, 50.8 МБ | 224.6 → 399.9 | 203.0 → 153.9 (−24.2%) |

Полное чтение и admission reader удорожают первое открытие. Небольшой TIFF в локальном прогретом сценарии немного медленнее и после открытия. Во всех новых сериях source opens=1, bytes=размер файла, reserve после close=0. Старые source counters недоступны (null), не выдаются за измеренный ноль.

Private/committed memory parent/owned workers опрашивалась каждые 10 мс; managed allocations измерены для parent. Это sampled peaks без worker GC allocation counters. TIFF1000 parent private peak 54.0 → 53.8 МиБ, workers 72.5 → 74.1 МиБ; дополнительно shared source reservation 556.9 МиБ. Shared mapping нельзя слепо складывать с private peaks или считать total physical residency.

Дополнительно **20 actual-window** прогонов (TIFF1000/PDF1000, 5 до/после), fake metadata + реальный worker. Измеряется готовность Frame на UI thread, не paint latency: [window-benchmarks.json](window-benchmarks.json). В baseline PDF1000 естественный первый кадр Ctrl+W отменялся. Измеряемый одинаковый сценарий явно выбирает страницу 1 в обеих версиях; это восстановило baseline 5/5, current 0/5. Такие результаты не названы естественным открытием без вмешательства.

Actual-window TIFF1000 initial 784.3 → 1523.4 мс, second-window 158.6 → 144.0; PDF1000 initial 553.5 → 785.7, second-window 488.6 → 288.8. При этом PDF child-random-page **31.5 → 124.9 мс** — регрессия в данном UI сценарии с конкурирующими миниатюрами/ROI. Причина по этим измерениям не доказана; выигрыш каждой UI операции не заявляется.

## Ревью и дополнительная гонка

Проведено независимое source review **Astra high**: [astra-review.md](astra-review.md). Найдена унаследованная гонка: повторный initial Refresh отменяет первый, same-context selection ошибочно считает загрузку завершённой. Исправлены обе фазы: после принятия каталога и во время первого render. Возобновляется подготовленный каталог/viewport без повторного content read, preference электронной формы сохранён. Два детерминированных теста проверяют обе фазы. Инициатор второго refresh в первоначальном baseline GUI trace не установлен; изменение timing само по себе исправлением не считается. Точные финальные проверки отражены в validation.json.

После исправления выполнены ещё **10 естественных открытий** actual main + Ctrl+W: TIFF1000/PDF1000, по 5 каждого, без принудительного выбора страницы. Все PASS, source opens=1, reserve после close=0. Подробности [natural-open.json](natural-open.json). Это отдельное подтверждение финального кода; предыдущие paired performance серии остаются закреплены за основным product pin `dfe30815` и не переписаны как измерения нового исправления.

## Границы сдачи

Protected host не читался/не менялся/не хешировался: metadata blob `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. Пользовательские untracked host, merge-only-09 и два stash сохранены. VM около 19.5 ГиБ RAM, перед большими прогонами несколько ГиБ свободно, диск около 41 ГиБ; большие fixture — hardlinks. Собственные процессы завершаются с deadline, guard освобождён.

OPEN: физическая идентичность same-size реплики, live domain/SMB/SQL acceptance, mega8 full render, полная legacy parity/A61 menu gaps. Cross-context dedup не реализован. Метрики не доказывают отсутствие всех UI регрессий. После ordinary push — остановка для coordinator review, без публикации.

## Воспроизведение

Команды выполнялись из корня репозитория, с `-c Release -p:DocViewTiffBackend=Native`; дополнительный аналогичный прогон с `Managed`. Общий focused filter:

```powershell
$filter='FullyQualifiedName~SourceSnapshotTests|FullyQualifiedName~ImageDisplay59Tests|FullyQualifiedName~ArchivePageCountMismatch60Tests|FullyQualifiedName~DocumentSession|FullyQualifiedName~ProcessRendererTests|FullyQualifiedName~DocumentFullPageCacheTests|FullyQualifiedName~DocumentViewerContentTests|FullyQualifiedName~UnusualDocumentReadTests|FullyQualifiedName~TiffRgbCoverageTests|FullyQualifiedName~PdfPipeline57Tests'
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release -p:DocViewTiffBackend=Native --filter $filter --logger 'trx;LogFileName=a62-native-final-source.trx'
```

Probe build/run и collector описаны в [README](../../../tools/validation/memory-source-62/README.md). Все первичные JSON/TRX/logs вне отчёта остаются локально в `C:\docView_migration\artifacts` и `tests/DocView.Tests/TestResults`. После финальных прогонов собственных WindowBenchmark, MemorySourceGuiProbe и ImagingWorker процессов не осталось; stand освобождён.
