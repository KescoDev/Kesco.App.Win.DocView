# Приоритет revision40.2 — общий GUI-аудит работы с изображениями

Уточнение пользователя10.10.2026 22:31 МСК: **Б ищет медленные, ошибочные и зависающие операции во всём приложении с любыми уже имеющимися поддерживаемыми изображениями**. TIFF-backend comparison — лишь отдельная часть. Существующие документы (включая119/200стр и1000стр), один большой маршрут,5полных прогонов, средние по действиям/целому и реестр дефектов с reproducer. Проверять GUI/SQL/файлы/IPC/codec/edit/save/cleanup по фактическим границам, не объявлять decoder виновником любой задержки. Новый корпус/30повторов не нужны; Б не ждёт Native для общего аудита. Ownership и fax pause прежние.

---

# Уточнение22:28 МСК:119 содержит200страниц; существующий1000-страничный документ тоже включить

Б находит уже имеющийся у агента1000-страничный документ и фиксирует фактические ID/path/hash/page count. Оба размера входят в общий маршрут из существующих документов. Metadata-only fixture не заменяет реальный TIFF; новый корпус не генерировать. Пять полных прогонов и среднее остаются.

---

# Уточнение GUI comparison revision40.1

Пользователь10.10.2026 22:27 МСК: использовать уже имеющиеся документы стенда, один большой GUI-маршрут,5полных повторов и арифметическое среднее. Не создавать новый benchmark corpus и не требовать30повторов/percentiles/soak. Сначала существующий Managed baseline; затем5на Managed и5на Native одного product commit. Сохранить все5исходных времен/результатов; failed/timeout не подменять0 и не исключать незаметно. Идентичность пакетов, correctness и source preservation прежние. Codec unit/regression fixtures А не запрещены этим упрощением GUI workload.

---

# TIFF-BACKEND-BENCHMARK-v1

Revision40. Common source d47d9563775bd1ecc4d1447292a8837ec40fb067.
А реализует C libtiff alternative, Б — independent GUI profiling. Один physical file — один owner; [ownership](../tasks/tiff-profiling-ownership-2026-10-10.json).

## Архитектурные варианты
1. **Рекомендован и назначен:** MSBuild property DocViewTiffBackend=Managed|Native, default Managed, conditional adapter/dependencies/assets, два независимых пакета. Native только внутри existing imaging worker, небольшой typed C shim + .NET interop. Наименьший runtime выбор, сохранённый fallback через повторную сборку Managed.
2. Два отдельно собираемых варианта worker с неизменным GUI. Это полезная внутренняя структура варианта1, если normal package builder выбирает и проверяет только свой worker; ручная подмена worker не метод сравнения.
3. Dual-backend package и runtime switch: удобно для переключения, но усложняет поставку/доказательство реально выбранного backend и создаёт риск silent fallback. Не реализовывать сейчас; рассмотрение после measurements. Выбор в GUI не является требованием этого задания.

MSBuild example интерфейса после реализации:
```powershell
dotnet build src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj -c Release -p:DocViewTiffBackend=Managed
dotnet build src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj -c Release -p:DocViewTiffBackend=Native
```
Сейчас property ещё не реализован; примеры — обязательный будущий контракт, не утверждение выполненной сборки.

## Данные передачи А → Б
А публикует docs/handoffs/native-libtiff-01/manifest-schema.json и два machine-readable package manifests schemaVersion=1. Минимальные поля:
- SourceCommit, SourceTree, Dirty=false, Configuration=Release, RuntimeIdentifier, SDK/runtime/package mode.
- RequestedTiffBackend, CompiledTiffBackend, native ABI, library version/source/hash, codec build options.
- Main exe/worker/managed adapter/native dependency file list с SHA256; relative paths; package manifest SHA.
- operation capability matrix Read/Inspect/Preview/NativeSamples/Encode/Prepare/Reopen/Convert/Annotations; common raw-copy отдельно. Unavailable и unsupported точно, no silent fallback.
- MeasurementSchemaVersion, available stage names, units, correlation semantics, missing measurements.
Реальная worker runtime identity проверяется из compiled implementation/ABI (через protocol/diagnostic event), не лишь env/имени каталога. Б отказывается сравнивать mismatched package/runtime. Нельзя заставлять Native report показывать Managed только потому, что wrapper requested так.
Stable handoff содержит immutable product commit и artifact hashes/доступные локальные пути. Пакеты/документы/traces не коммитить. Передача не разрешает merge moving sibling branch.

## Measurement schema и общие условия
RunId, ScenarioId, StepId, Iteration, Seed, BackendRequested/Actual, source/package/corpus/runner hashes, PID/starttime/processRole, OperationId/RequestId/ParentId, Stage, startTick/durationTicks/frequency, Outcome, Known/UnknownReason. Cross-process correlation не вычитает несинхронизированные clocks без проверки clock-domain. Existing binary IPC version согласуется А; stdout не для произвольных профилей.
Stages называются по фактически измеренной границе; nested durations не складываются. Unknown null, sampling interval и instrumentation overhead видимы.
GUI timing наблюдает фактический результат; backend identity и content parity обязательны. А даёт symmetric hooks, Б независимый stopwatch/profiler и aggregation.
Managed/Native от одного source, corpus/options/quality/cache/logging/worker limits одинаковы, CPU + full-page cache OFF baseline. Не сбрасывать OS cache; process-cold и filesystem-cold разные состояния.
Production DocView SingleInstance остаётся SID+SessionId+product, без deployment root/backend suffix. Нельзя открыть обе comparison версии как независимые primary в обычном пользовательском сеансе. Запуски последовательны или используют ранее разрешённые synthetic invocation namespaces.
Console --console остаётся GUI+observer; её присутствие отдельный factor, file logs полны при любом preset.

## Границы и завершение
TIFF codecs CCITT G3/G4 разрешены; fax workflows paused. Protected host/legacy/main/submodules/tags, original SQL/schema checks OFF/full-page cache default OFF/ADR0007 остаются. Native correctness не выводится из benchmark, benchmark winner не выводится из C vs C#.
Б делает baseline независимо; отсутствие Native не оправдывает отсутствие runnable mega scenario. Полное сравнение имеет естественную зависимость от А. А не ожидает performance recommendation для выпуска двух correctness-checked variants.
Первое применение новой схемы фиксируется immutable handoff. Coordinator-owned contract не переписывать одновременно; предложить additive change через собственный handoff.

## Проверенные первичные источники (10.10.2026)
- MSBuild conditions: https://learn.microsoft.com/en-us/visualstudio/msbuild/msbuild-conditions
- Properties/CLI: https://learn.microsoft.com/en-us/visualstudio/msbuild/msbuild-properties
- libtiff upstream (stable4.7.2 на дату review): https://libtiff.gitlab.io/libtiff/
- Typed shim обоснован variadic tag API: https://libtiff.gitlab.io/libtiff/functions/TIFFGetField.html
- Allocation limits/per-handle handlers: https://libtiff.gitlab.io/libtiff/functions/TIFFOpenOptions.html
- RGBA conversion limitations: https://libtiff.gitlab.io/libtiff/functions/TIFFReadRGBAImage.html
Upstream allocation limits не ограничивают всю память process/external buffers. RGBA display conversion не гарантирует сохранение исходной глубины/цветовой семантики.
