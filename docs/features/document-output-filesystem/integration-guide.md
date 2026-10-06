# B14.03: подключение изолированного локального вывода

06.10.2026. Не подключено к startup/UI/archive production path. Это реальный
проверенный Windows local transport готовых bytes, а не подготовка TIFF/PDF/метки.

## Минимальная композиция

```csharp
// validPlan получен через существующий OutputPlanBuilder/OutputPlanReview.
// artifactSource и currentFacts принадлежат существующим production owners.
await using var publisher = new LocalDiskOutputPublisher();
await using var destination = await publisher.RegisterDestinationAsync(
    trustedLocalUnsyncedDirectory, confirmedUnsyncedLocal: true, token);
await using var workflow = new DiskOutputWorkflow(artifactSource, publisher, currentFacts);
var request = new DiskOutputRequest(Guid.NewGuid(), validPlan, destination.Destination);
var batch = await workflow.ExecuteAsync(request, token);
// Показывать ordered per-item results, а не успешный bool всего batch.
```

Этот happy-path example предполагает успешный cleanup. В полном wiring необходимо
сохранить references workflow/publisher/registration при quarantine и обработать
results до Dispose; нельзя потерять owner в catch либо обойти его новым instance.
`DisposeAsync` workflow при unresolved cleanup бросает безопасное исключение и
оставляет ClosedQuarantined. `RecoverCleanupAsync` после этого остаётся доступен.
Повторный Dispose после успешного recovery завершается (старый close result не
используется как разрешение забыть ресурс). Publisher disposal при active leases
тоже возвращает safe CleanupRequired exception и остаётся доступен для их cleanup.

Source port возвращает `DiskOutputPreparation<IDiskOutputArtifactLease>.Completed`
с finished technical borrow; при refusal до transfer сам чистит свои ресурсы.
Пример bridge **после** получения готового pin/hold от trusted owner:

```csharp
// pinnedReadHandle уже открыт owner, async, read-only, без допуска изменения bytes.
// Никакого UI filepath в Application и никакого повторного open по descriptor.
var local = FinishedDiskOutputArtifact.BorrowLocal(preparation, pinnedReadHandle,
    exactFinishedLength, releaseExistingOwnerHold);
// Для archive только после существующих LogDownload и подготовки точной метки:
var archive = FinishedDiskOutputArtifact.BorrowArchive(preparation, pinnedReadHandle,
    exactFinishedLength, existingArchiveAdmission, releaseExistingOwnerHold);
// Эти альтернативы взаимоисключающие; один handle передаётся ровно одной аренде.
```

Constructor failure ничего не transfer: caller закрывает handle и освобождает hold.
Successful transfer передаёт close handle/hold в lease, а lease — workflow. Source
не удаляется, Byte API/paths не добавлены в Domain/Application. Properties metadata
не выполняют I/O; actual stream используется Infrastructure publisher. Source owner
гарантирует неизменность bytes и удерживает ресурс до ReleaseAsync. Reader gate
исключает concurrent cleanup; закрытие stream и hold retry независимы.

## B12/B13 и production gates

`IEditingArtifactLease` содержит metadata и DisposeAsync, не технический reader.
`ProcessEditingArtifactProvider.Output.cs` использует private ArtifactLease,
targets/readers; публичного безопасного borrow-read seam нет. B13
`ProcessDocumentSaveArtifactStore` имеет VerifyAsync/internal ResolveForStaging,
но path/verify сами по себе не lifetime pin. Его B13 protocol не менять/не
использовать private coordinators напрямую. Agent A должен открыть маленький
trusted reader/hold seam в существующем owner и предоставить этот bridge либо
передать уже готовый приватный файл с удерживаемым handle. Это **named production
gate**, не выдуманный второй store или `ReadAllBytes` fallback.

Архивные IDs/admission — декларация trusted audit/mark preparation owner.
Положительный LogDownloadId сам по себе не доказывает SQL, byte fidelity или
реальную метку. Сохранить existing server-visible audit-before-mark/output pattern,
пять insert targets doc/image/computer/path/reason, server-owned employee/time,
reason/path projection и отсутствие local audit. New read/write workflow, SQL,
процедуры/DDL не добавлены. Synthetic fixtures этого не подтверждают.

`IDiskOutputReleaseFacts.ReadAsync` возвращает ровно один fresh OutputItemFacts
для exact item, текущие rights/support и version/revision/availability. Native
publisher зовёт guard после последних candidate observations перед commit,
повторяет при race. Операция не становится бессрочной permission capability;
source/rights owner остаётся ответственным за своё реальное наблюдение и leases.

## Lifetime и recovery

| State | Execute | RecoverCleanup | Close/Dispose |
| --- | --- | --- | --- |
| Ready | Начать один batch | Nothing to release | Closed |
| Running | Skipped Busy | Busy | Cancel/drain current, затем cleanup |
| Quarantined | Skipped CleanupRequired | Retry максимум двух retained leases | Closed либо ClosedQuarantined |
| Recovering | Busy | Busy | Drain recovery, без publication |
| Closing | OwnerClosed | Busy пока close owns drain | Один shared close task |
| ClosedQuarantined | OwnerClosed | Explicit retry, не reopen owner | Dispose не забывает lease |
| Closed | OwnerClosed | Nothing to release | Idempotent |

Failed/TimedOut release обоих видов проверен; второй release пробуется независимо.
Следующий item и следующий batch не acquire resources до recovery. Unknown или любой
ProtocolViolation стопит текущий batch с ordered NotAttempted; обычный known failure
при подтверждённом cleanup допускает следующие элементы. Published остаётся фактом.
Цикл recover не имеет unbounded retry/queue: только явный вызов на том же owner.

При native Unknown destination lease сохраняет reservation/identity pin/digest;
его Release отказывает и workflow quarantine блокирует новые submissions.
Перед cleanup recovery владелец вызывает:

```csharp
var observation = await publisher.ReconcileAsync(request.OperationId, itemId, token);
// Published/known no-effect observation сохраняется отдельно от старого Unknown receipt.
// Unknown -> не replay, не удалить target, не считать его своим по имени/размеру.
if (observation.Status != DiskOutputStatus.Unknown)
    await workflow.RecoverCleanupAsync();
```

Reconcile использует удержанную Windows volume/file identity и streamed SHA256;
совпавшее чужое имя/length не является доказательством. Unknown не заменяется
автоматическим retry; consumer явно учитывает reconciliation receipt. Evidence
process-local: crash/power-loss durable record store в задачу не входит.

## Ограничения платформы и budgets

Windows fixed local NTFS исполнен на VM; UNC/mapped network/removable/reparse root,
unknown/cloud-synced без confirmed owner capability не поддерживаются. Trusted
owner контролирует destination namespace/ancestor lifetime; hostile replacement
каталога/предков не покрывается этим path-based adapter. Registration close
предотвращает новые reservations и удерживает текущие, не удаляет directory/targets.
Wait close registration <=30 s; expiry требует cleanup и сохраняет закрытый ID.
Не выдавать это исключение за остановку ещё работающего job.

32 registrations, 2 leases/writers, 8 admitted jobs, 2 owned executor pumps,
64 KiB buffer, artifact <=2 GiB, total reserved staging <=4 GiB, 4096 probes
(включая base). Limits можно уменьшить, не увеличить сверх этих maxima.
Exceed -> CapacityExceeded; finite search exhaustion -> CollisionExhausted.
Каждый executor job имеет cooperative <=2 min, workflow default2 min, release15 s.
Kernel call не насильно прерывается; started jobs awaited, native supervision для
неподдерживаемых сред здесь не обещано. Нет atomic batch/cross-volume/SQL+FS или
power-loss guarantees.

Name component <=255, full target path <=240, registration directory <=200;
это conservative long-path gate, не Domain/MAX_PATH business rule. Reserved/control/
invalid names, trailing dot/space отвергаются. Automatic platform projection
приходит **до** plan; custom input не repair/truncate. Earlier extensions/Unicode
сохраняются. Directory/junction candidate occupied; но reparse directory как
сам registration rejected. Metadata/rename/delete/native handles off caller context.

Fault hook опционален и не подключён по умолчанию. Paths/hashes/bytes/reason/raw
exceptions нельзя писать в telemetry. Counters и closed issue достаточно;
зависимости/логирующий framework не добавлены. Full native-output/annotation/stamp
fidelity, реальная DB rights/audit и финальный GUI остаются у А; candidates должны
попасть в единственный shared DIV до production wiring.

## B14.03-C1 lifetime / deadline correction

Constructor теперь валидирует limits и narrow test options **до** создания executor.
При synchronous отказе не возникает owned asynchronous lifetime, который caller
не может Dispose. Actual created/started/drained worker tasks доступны только
opt-in instance `LocalDiskOutputTestOptions.WorkerObserver`; observer не получает
paths/content, его exceptions изолированы. Callback короткий, неблокирующий,
без I/O; порядок Created/Started callback относительно scheduling не обещается,
Dispose await фактических pumps гарантирует все Drained observations.

Третий optional constructor argument `testOptions` — только regression seam:
`new LocalDiskOutputTestOptions(JobTimeout: TimeSpan.FromSeconds(1))` уменьшает
internal deadline на **том же** executor linked-token path. В production оставить
null: job deadline2min, два pumps/max8 admission не изменены. Test timeout только
1ms..2min; invalid options отвергаются до worker acquisition. Ни global mutable
counters, ни другой executor не добавлены. Existing constructor calls совместимы.

Publisher сохраняет outer token отдельно от job token. Internal deadline с live
outer до commit → Failed/TimedOut, cleanup и next permitted item без ложного
ProtocolViolation. Outer caller cancel → Cancelled; whole-batch timeout/owner close
продолжают mapping существующего workflow. Если ни один token не отменён, чужой
OCE по-прежнему даёт ложный Cancelled receipt и existing protocol validation
останавливает batch. Confirmed rename остаётся Published даже при истечении job
deadline после него. Genuine Unknown сохраняет bounded reconcile/quarantine;
автоматического replay нет. Application/Domain не изменены.

Таблица provenance и pre-code contract: implementation-assignment.md, section
B14.03-C1; отдельные commands/results — correction-handoff.md и validation.md.
Historical B14.03 handoff/measurements сохранены; production gates выше не сняты.
