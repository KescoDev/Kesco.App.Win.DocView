# Document Image Editor performance harness — A-IMG-PERF-01

Отдельный измерительный код для pinned baseline `2c02b540d599e7bebb695ae05d3bc891da826570`. Существующие product/solution/config/Guard не изменяются. Full-page cache OFF baseline и отдельный явно включённый ui-full-cache experiment, CPU backend, no SQL/archive registration/schema checks. По указанию пользователя сравнение других библиотек отложено. NuGet dependencies наследуются только от архивированного baseline: LibTiff.NET2.4.660, PDFiumCore155.0.8044 и его существующие WPF/Skia dependencies.

## Подготовка

Нужны Windows/.NET10SDK, WPF desktop session, исторический commit и stand Guard438ee53. Пример из корня checkout, PowerShell; все имена каталогов уникальные, существующий corpus не перезаписывается:

```powershell
$artifactRoot = Join-Path ([IO.Path]::GetTempPath()) ('docview-img-perf-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $artifactRoot
git archive --format=zip --output="$artifactRoot/baseline.zip" 2c02b540d599e7bebb695ae05d3bc891da826570
if ($LASTEXITCODE) { throw 'Pinned archive failed' }
Expand-Archive -LiteralPath "$artifactRoot/baseline.zip" -DestinationPath "$artifactRoot/source"
$baselineSource = "$artifactRoot/source"
dotnet build "$baselineSource/src/DocView.Imaging.Worker/DocView.Imaging.Worker.csproj" -c Release -r win-x64 -p:DocViewSkipPublishedWorkers=true -p:UseSharedCompilation=false -nodeReuse:false -m:1
if ($LASTEXITCODE) { throw 'Worker build failed' }
dotnet build tools/performance/document-image-editor/Measurement/DocView.EditorPerf.Measurement.csproj -c Release -p:DocViewBaselineRoot="$baselineSource" -p:UseSharedCompilation=false -nodeReuse:false -m:1
if ($LASTEXITCODE) { throw 'Measurement build failed' }
dotnet build tools/performance/document-image-editor/Supervisor/DocView.EditorPerf.Supervisor.csproj -c Release -p:DocViewBaselineRoot="$baselineSource" -p:UseSharedCompilation=false -nodeReuse:false -m:1
if ($LASTEXITCODE) { throw 'Supervisor build failed' }
$workerExecutable = "$baselineSource/src/DocView.Imaging.Worker/bin/Release/net10.0/win-x64/DocView.Imaging.Worker.exe"
```

Не запускать restore/build/format одновременно с native/GUI run и не пересобирать его исполняемый harness. Все ProjectReference/compile links идут в private baseline archive, включая readonly job owners. Архивы/build outputs и raw receipts остаются вне Git/ignored bin,obj. Не применять историю/изменения другой ветки.

## Прогон

`Invoke-Measurement.ps1` проверяет RAM>=2.5GiB и C:>=10GiB, хэш неизменённого Guard438ee53, берёт `Local\DocView.AgentAB.StandLease`, затем запускает retained supervisor. Guard admission/release inventories неизменны; чужие SessionId фильтрует исходный Guard, unreadable runner текущего session продолжает отказывать. Во время исполнения private job membership заменяет гоняющиеся CIM snapshots; при release Guard делает свежую проверку. Это не разрешение shared SQL mutation.

```powershell
$invoke = 'tools/performance/document-image-editor/Invoke-Measurement.ps1'
& $invoke -ArtifactDirectory $artifactRoot -WorkerExecutable $workerExecutable -Mode self-check
& $invoke -ArtifactDirectory $artifactRoot -WorkerExecutable $workerExecutable -Mode corpus
& $invoke -ArtifactDirectory $artifactRoot -WorkerExecutable $workerExecutable -Mode measure
& $invoke -ArtifactDirectory $artifactRoot -WorkerExecutable $workerExecutable -Mode ui
```

Каждый mode требует свежий `lease-MODE` directory. Создать повтор с hard links на проверенные immutable fixtures:

```powershell
$repeatRoot = Join-Path $artifactRoot 'repeat-ui-cache'
& tools/performance/document-image-editor/New-Repetition.ps1 -CorpusRoot $artifactRoot -ResultDirectory $repeatRoot
& $invoke -ArtifactDirectory $repeatRoot -WorkerExecutable $workerExecutable -Mode ui-cache
```

| Mode | Сценарий |
| --- | --- |
| self-check | Stopwatch100ms, отдельный16MiB allocation500ms; numeric evidence + actual job exit |
| corpus | Streaming TIFF/PDF generator. Historical scan200 SHA проверяется до copy; при отсутствии генерируется тем же baseline StressCorpus, затем SHA обязателен |
| measure | Viewer persistent/worker-cold отдельно; editor copy/inspect/one-shot; legacy PDF18/200DPI; selected-page fidelity, notes/native output, stamp composition, cancel/restart, malformed input |
| ui | Реальный compiled baseline editor, synthetic authority ports, virtualization/scroll30×20ms, current edit/undo/redo/crop/annotation, zoom/pan/normal close |
| ui-cache | Тот же compiled editor + exact per-page immutable thumbnail key; source validator/rights/revision gates остаются;16MiB/64 LRU, full frame не cached |
| lifecycle | N3 private preparation/close, source SHA, independent native-grid WIC TIFF check, controlled owned worker failure/restart |
| ui-lifecycle | Два независимых окна, repeated open/close, close с outstanding renderer task, rapid A→B→A; Closing/Closed events, early state. После первого FAIL только labelled manual Refresh diagnostic и owned close |
| ui-navigation-fix | Benchmark-only single Refresh после drained rapid demand при missing frame; проверяет гипотезу attempted/completed, не меняет Core и не является production retry loop |
| ui-full-cache | Тот же реальный WPF harness с явной штатной FullPageCacheEnabled=true (8/128MiB); first/last revisit calls/pixels, edits, scroll, normal close. Default остаётся OFF |
| ui-full-cache-lifecycle | Тот же lifecycle harness с ON: close с outstanding decode, repeated open/close, независимые документы, rapid A→B→A и actual Closing/Closed events |
| cache-contract | Один actual pinned LRU contract для capacities1/3/8: count/byte eviction, touch, owner/view/revision/dimensions, oversize, independent thumbnails; current baseline OFF bypass проверяется отдельно |
| cache-session | Один настоящий session + real native worker contract для OFF/capacity1/3/8: revisit counts/hashes, synthetic unsupported evidence, size miss, rotate/undo, stale revision, cancellation до/после native result, synthetic revocation, owner close |
| ui-presentation | Изолированный реальный WPF presenter1000metadata/5actual decoded frames: reset collection/recreate bitmap vs stable current row/O(1) frozen bitmap LRU; counts, allocations, UI stage отдельно от Composition wait |
| tiff-gray | Gray8/MINISBLACK/TOPLEFT stripped corpus: raw ReadEncodedStrip + exact baseline bilinear taps,4strip buffers;86frame hashes |
| tiff-lzw | То же + own range-dictionary LZW, exact-grid packing;27fullstrip comparisons,2known streams,5malformed streams;86frame hashes |
| pdf-meta | MegaPDF под512MiB: size-only experiment и reopen-per-page с actual baseline PdfNativeGeometry.Read. Только второй сохраняет tested geometry contract |

Для TIFF experiments требуется неизменённый оригинальный `measure-operations.jsonl` как pixel reference в новом result root (copy только своего файла). Например:

```powershell
$grayRoot = Join-Path $artifactRoot 'repeat-lzw'
& tools/performance/document-image-editor/New-Repetition.ps1 -CorpusRoot $artifactRoot -ResultDirectory $grayRoot
Copy-Item -LiteralPath "$artifactRoot/measure-operations.jsonl" -Destination "$grayRoot/measure-operations.jsonl"
& $invoke -ArtifactDirectory $grayRoot -WorkerExecutable $workerExecutable -Mode tiff-lzw
```

## Метрики и безопасный export

Supervisor25ms samples — только processes собственного job: parent и worker sum private/WS/handles/threads. Outer job1GiB/16processes, nested512MiB/1process для native-only local modes; independent15min deadline, wrapper16min. Нормальный actual child exit0, job membership0, finite stdout/stderr drains, successful unchanged Guard release нужны для успешного harness receipt. Parent CPU/allocations охватывают все его threads. Native2203 event даёт реальные exited-worker CPU/peak counters; viewer этих events не имеет, метрика unavailable, не0. Job IO включает pipes, не только диск.

Child console dependency messages подавлены; только typed success/failure type receipt. Journal never formats ILogger messages/scopes/exceptions. Source contents, credential env и raw exception text не экспортируются. Raw JSONL содержит только synthetic fixed names/numbers/frame hashes; сохраняется private. Supervisor success означает завершённый инструмент/ownership, не PASS всех product сценариев: positive megaPDF/rapid-navigation FAIL обязаны остаться FAIL.

```powershell
& tools/performance/document-image-editor/Summarize-Measurement.ps1 -RunDirectory @($artifactRoot,$repeatRoot,$grayRoot) -OutputDirectory "$artifactRoot/summary"
```

Export содержит baseline.csv и safe runs.json. Файлы pixel-reference без соответствующего supervisor не агрегируются второй раз. `RunComplete=false` исключает partial trial из performance comparisons. p95 nearest rank только N>=20valid; process-cold requests отдельно, viewer-thumbnail warmN19 из20total. Нельзя объединять cold/warm для красивого p95. Failed timing сохраняется отдельно в Failures; forced/aborted case никогда не success. Дополнительно экспортировать hashes binaries до каждого run, corpus/environment/config и final cleanup как в опубликованном audit receipt.

## Верификация

Focused format только собственных `.cs`, затем verify/build; environment MSBuild variables действуют только в этой команде:

```powershell
$env:DocViewBaselineRoot = $baselineSource
$env:MSBUILDDISABLENODEREUSE = '1'
$env:UseSharedCompilation = 'false'
$ownedFiles = @(Get-ChildItem tools/performance/document-image-editor/Measurement -Filter '*.cs' -File | ForEach-Object FullName)
dotnet format whitespace tools/performance/document-image-editor/Measurement/DocView.EditorPerf.Measurement.csproj --include $ownedFiles --no-restore
dotnet format whitespace tools/performance/document-image-editor/Measurement/DocView.EditorPerf.Measurement.csproj --include $ownedFiles --no-restore --verify-no-changes
dotnet format whitespace tools/performance/document-image-editor/Supervisor/DocView.EditorPerf.Supervisor.csproj --include tools/performance/document-image-editor/Supervisor/Program.cs --no-restore
```

Остановиться на correctness/ownership/deadline failure, сохранить первый receipt. Не повторять failed long bursts20раз; recovery — отдельный diagnostic. Закрытие GUI должно породить actual Closed event, cleanup — фактический native exit/job membership и file count. Только known retained own processes можно остановить; orphan files после принудительного failed trial удалять только по проверенным literal private paths. Системный file cache, GC settings, OS/GPU/DPI, Guard/job/rights bounds не ослаблять.

Основной [отчёт](../../../docs/audits/document-image-editor-performance/report.md) отделяет baseline, isolated experiments, source hypotheses и future production patch ownership.

## Возобновление после расширения RAM / рестарта VM

Подготовка без native/GUI runs:

```powershell
& tools/performance/document-image-editor/Prepare-Validation.ps1 -ArtifactRoot $artifactRoot
```

После появления >=2.5GiB свободной RAM и >=10GiB свободного диска:

```powershell
& tools/performance/document-image-editor/Invoke-FinalValidation.ps1 -ArtifactRoot $artifactRoot
```

Скрипт создаёт новый private epoch, проверяет hashes snapshot/worker, заново format/verify/build, затем последовательно выполняет self-check, capacity contract, actual native cache-session contract, presentation, OFF UI, ON UI, OFF/ON lifecycle и per-page thumbnail experiment. Перед каждым run действует прежний admission/Guard/job/deadline. Первые2page returns — warmup; ещё20short/6huge returns — отдельный warm group. OFF/ON сравниваются в одном boot/RAM epoch,46warm frame hashes должны совпасть. Native calls на warm ON записываются отдельно: cache miss не скрывается как performance success. Baseline и первые эксперименты до рестарта остаются отдельной эпохой; напрямую сравнивать их latency с post-restart запрещено.

Native failure сохраняет первый receipt и останавливает новые стадии; failed product operations остаются в CSV даже при нормальном завершении harness. Скрипт ничего не коммитит/публикует. После прогона агент проверяет результаты, дополняет report, агрегирует старые и новые строки с раздельными EnvironmentKey, экспортирует final receipt и выполняет обычный push только в свою ветку. FinalValidationDirectory позволяет Export-AuditReceipt включить доказательство последнего pipeline. Private TEMP следует сохранить при рестарте: если corpus/snapshot утрачен, воспроизвести его через начало этого README и явно создать новую measurement epoch.

Имена новых epochs сокращены до `fv-MMdd-HHmmss-XXXXXXXX`: неизменённый Guard добавляет к JSON имени GUID и `.tmp`, а Windows PowerShell использует API с legacy MAX_PATH. Обёртка до lease проверяет длину самого длинного Guard temporary path; при >=260 символов нужен более короткий private каталог. Не включать системные long-path настройки и не менять Guard ради стенда.

При внешнем прерывании сохранять исходный trial, запускать недостающий режим в свежем коротком каталоге и не пересобирать DLL между парой OFF/ON. Для текущей восстановленной серии:

```powershell
& tools/performance/document-image-editor/Complete-Validation.ps1 -EpochDirectory $epochDirectory -FullPageOnDirectoryName ui-full-cache-resumed -FullPageOnLifecycleDirectoryName on-life-final
```

Finalizer требует normal actual exit0/empty owned job/lease proof для всех девяти стадий, одинаковые бинарные SHA и EnvironmentKey пары OFF/ON и46pixel comparisons. Отдельно сохраняет product FAIL и исключённые incomplete/manual-close/path-length trials. Это завершение измерений, не production acceptance. Во время GUI-прогона тестовые окна закрывает сам harness; ручное закрытие делает trial непригодным для проверки штатного сценария.
