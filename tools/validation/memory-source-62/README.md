# Проверки снимка исходника в памяти

Все запуски конечные, без production SQL/SMTP/печати/сканирования. Основной
backend — Native. Дистрибутив эти инструменты не публикуют.

## GUI

```powershell
& .\tools\validation\memory-source-62\Invoke-Gui.ps1 `
  -Worker <Native-ImagingWorker.exe> -ArtifactDirectory <новая-папка>
# Также: -Format PDF и отдельно -FullPageCache.
```

Настоящие main и Ctrl+W, общий DocumentSessionRegistry, настоящий worker,
синтетические метаданные и TIFF/PDF. После admission исходник удаляется;
оба окна продолжают листать страницы и строить миниатюры. Проверяются
нулевые дополнительные чтения и освобождение последним потребителем.
Wrapper ограничен 55 секундами и завершает только свой точный процесс.
Общий стенд/mutex не занимает; application/worker cleanup обязателен.

## Сравнение производительности

`Benchmark/Benchmark.csproj` принимает `-p:MemoryProofRoot=<путь-исходников>`
для сборки одинакового harness против закреплённого before checkout и
текущего кода. Основной проект не переключается и local work не теряется.

```powershell
dotnet build .\tools\validation\memory-source-62\Benchmark\Benchmark.csproj `
  -c Release -p:DocViewTiffBackend=Native -o <отдельный-output>
& <Benchmark.exe> <worker> <архивный-fixture-root> TIF 1000 <результат.json>
```

Пять повторов каждого сценария; исходник под ожидаемым архивным именем
предоставляется отдельной read-only fixture hardlink. Это подготовка теста,
не дисковый кеш нового read pipeline. Перед/после используются те же файлы,
размеры 1600/110, страницы, повороты и ROI. Файловый кеш ОС не очищается.
`second-consumer` измеряет renderer sharing, настоящие окна проверяются
отдельным GUI инструментом. Source counters доступны только новой версии;
для baseline они намеренно `null`, а не выдуманные измерения.
Память — 10 мс samples private/committed bytes parent и owned workers;
shared source reservation учитывается отдельно, её нельзя дважды суммировать.

Для больших документов можно задать **в процессе замера**
`DOCVIEW_SOURCE_SNAPSHOT_TOTAL_MIB=1536` и
`DOCVIEW_SOURCE_SNAPSHOT_FILE_MIB=1024`. Продуктовые значения по умолчанию
512/256 МиБ этим не изменяются. До запуска проверять доступную RAM.

## Сравнение кадров и пределы

- `Parity/Parity.csproj`: `Parity.exe <worker> <output.json> <corpus-dir>...`.
  Сравнивает path-route того же decoder с actual ProcessPageRenderer snapshot
  по пикселям, геометрии, слоям и предупреждениям всех страниц. После первой
  admission fixture hardlink удаляется. Проверяет hashes оригиналов до/после.
  Hardlinks и результаты создаются только вне репозитория в отдельной папке.
- `Limits/Limits.csproj`: `Limits.exe <worker> <output.json> <oversized-file>...`.
  Проверяет отказ 256 МиБ без чтения содержимого/резервирования, затем
  admission в явно заданном 1536/1024 МиБ бюджете. Это **не** full-page decode.
- `SourceSnapshotTests` дополнительно проверяют shared cancellation,
  частичное чтение, crash, timeout, сохранение reservation до exit,
  несовместимый старый worker, оба byte order TIFF и damaged later IFD.

В JSON не сохраняются пиксели, исходные байты или тексты документов.
Проверка отсутствия source-cache файлов ограничена owned fixture directory
и анализом read-pipeline API; это не глобальная трасса всей файловой системы.
Редакторские staging/journal не являются снимком просмотра и не удаляются.
