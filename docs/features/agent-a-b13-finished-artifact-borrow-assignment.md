# B13-FBR — контракт до реализации

Task: `docs/tasks/agent-a-b13-finished-artifact-borrow.md`.
Assignment SHA: `26d74b1e440414bc6710fd8ebe30379d7c08c4cc`.
Starting HEAD: `ec390f7c72b7e1a52ce5b85a32d319a623837c97`.
Предыдущий B13-RD принят на `f68a1e9`; review/state/tasks принадлежат координатору.

## Источники и границы

Прочитаны actual `ProcessEditingArtifactProvider.cs` (reader/seal/release),
`.Output.cs` (guarded prepared output), `.Save.cs` (exact durable-copy admission),
`DocumentSaveArtifact` и private cleanup/save protocols. Retain проверяет token,
target, source format, preferred output, pages, bytes, SHA256 case-insensitively.
Этот predicate выделяется один раз и используется обоими маршрутами; durable-copy
worker, limit2min, cancellation/retain protocol и cleanup не меняются.

Read-only GitHub sources Agent B: accepted `25dc81831cf1a670d4563da38574d349ee3b102a`
(`DiskOutputPorts.cs`, `FinishedDiskOutputArtifact.cs`), current coordination
`a3ab6145f55707af61c564f5ec096527e3ee6609` (`integration-guide.md`). Bridge требует
already-open async read-only seekable FileStream, length и
`Func<CancellationToken, ValueTask>` releaseHold. Constructor failure не принимает
ресурсы; release stream/hold независимы и retryable. B files не импортируются.

Legacy baseline `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`, Data gitlink
`e04c55a34e04b207020138eadbacd9336fee0159`, Document gitlink
`cde65781b44a50b6abeef150baec2e23688e6cbd` сохраняются. Это technical lifetime
primitive без нового business behavior/DIV/SQL, LogDownload, mark, output audit,
DB authority, coordinator/store, UI/startup или B14 wiring.

## API и admission

Internal `BorrowFinishedSaveArtifactAsync(DocumentSaveArtifact, CancellationToken,
Action<FinishedArtifactBorrowStage>? observer = null)` возвращает internal
`FinishedDocumentSaveArtifactBorrow`. Observer — короткий необлокирующий opt-in
regression checkpoint без path/content/handle; production оставляет null.

Под resourcesSync: closed provider rejected, общий exact predicate и одна
per-token reservation (не второй artifact store). Concurrent/second acquire
отказывается сразу, а не создаёт дополнительную очередь. Existing lease gate
получается до open. Reservation имеет lifetime только текущего acquire/hold.
Gate ожидание связано с caller, provider, lease и acquisition limit2min.
Reservation остаётся до ОБОИХ фактов: actual stream safe-handle close и reader
hold release. Их порядок независим; прежние duplicate callbacks не снимают
reservation следующего borrow того же token. FileStream close callback содержит
только наблюдение закрытого дескриптора и bookkeeping, не delete/IO/new store.

Open/Length/Position выполняются на полностью наблюдаемом pool task, без IO/await
под resourcesSync. Target вычисляет existing private protocol. FileStream:
Open/Read/Share.Read, Asynchronous|SequentialScan, buffer64KiB, position0,
length точно соответствует зарегистрированным bytes. Owner открывает SafeFileHandle
и передаёт его в internal FileStream subclass с фиксированным Name без private path.
Сам handle не является privacy sandbox для доверенного native consumer; raw
dependency exceptions по-прежнему не допускаются в logging/receipt API.
Constructor failure закрывает ещё не переданный SafeFileHandle. Windows guard уже запрещает
write/delete/rename; нет reopen у consumer, полного buffering или повторного hash
при acquire. SHA256 опирается на sealed worker receipt; streamed tests проверяют
actual bytes независимо. Failure before return закрывает stream/reader/reservation.
Started local kernel open не прерывается насильно: его завершение наблюдается,
затем cancellation и cleanup; это не hard native syscall timeout guarantee.

## One-shot ownership/state

`Length` — immutable scalar без IO. `Transfer<T>(Func<FileStream, long,
Func<CancellationToken, ValueTask>, T>) where T : class` вызывает только короткий
trusted synchronous constructor; этот callback не выполняет IO/await и не
публикуется в Domain/Application. Constructor failure/null не transfer.
Успешный возврат constructor атомарно переводит Ready → Transferred. Handle
закрывает consumer; отдельный callback освобождает только existing reader hold,
не stream/source/published target. Второй transfer запрещён.

| State | Handle owner | Reader/reservation owner | Close/cancel |
| --- | --- | --- | --- |
| Acquiring | acquire | acquire | linked cancel, observed open/drain, cleanup |
| Ready | borrow object | borrow object | caller/provider/lease cancellation запускает owned pre-transfer cleanup; Dispose наблюдает его |
| Transferred | trusted consumer | callback supplied to consumer | borrow Dispose/cancel не закрывает consumer handle; provider waits hold |
| Releasing before transfer | borrow cleanup task | borrow cleanup task | stream close и hold release пробуются независимо; shared task |
| Cleanup failed, not observed | retained failed step | retained failed step | первый Dispose сообщает failure уже завершённой automatic cleanup; не скрывает её retry |
| Cleanup failed, observed | retained failed step | retained failed step | следующий explicit Dispose retry только незавершённых steps |
| Released | nobody | nobody | idempotent, no duplicate ExitReader |

Pre-transfer cancellation registration хранится у borrow; cleanup task также
хранится и наблюдается Dispose. Нет detached work/finalizer/retry loop/timer,
кроме finite deadline. Provider/lease close автоматически отменяет Ready borrow,
но после transfer ждёт explicit consumer release. Release callbacks сериализуются;
один успешный ExitReader/reservation removal. Cleanup exception — фиксированный
safe message без raw dependency exception/path/hash. Common logger содержит лишь
closed outcome/exception type, не descriptor/content/token.

## Порядок и проверки

1. Этот contract → shared predicate/new acquire/one-shot owner в whitelist.
2. Визуальный этап неприменим: UI запрещён заданием; accepted B13-RD UI неизменен.
3. Новый `DocumentSaveArtifactBorrowTests.cs`: actual native prepared PDF/TIF,
streamed hash/length/flags; all descriptor/provider refusal; cancellation
before gate/wait/after physical open; single active/transfer/release; constructor
and consumer failures; independent cleanup retry; lease/provider close ordering;
Windows actual write/rename/delete refusal; retain coexistence and bounded-buffer
large read. White-box fixture reader gate, если понадобится, явно test-only:
не новый production port и не reflection в будущем bridge.
4. Focused format/verify, Release solution, new+existing output/save/lifetime/
architecture regressions; full unfiltered opt-ins with finite native supervisor.
Первый FAIL сохраняется. No GUI claim для non-UI primitive.
5. Whitelist/diff/plan/B-roots/coordinator check, validation/handoff, own branch
normal push и remote SHA; затем review/poll, без B14 activation.

Fresh release facts, archive audit/mark admission, shared DIV/composition ownership,
native SQL2008R2/production parity и отдельная Agent B activation остаются gates.
