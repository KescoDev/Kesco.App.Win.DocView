# B14.03: контракт перед кодом

Starting SHA / task commit: `03f9c6465528a5dc0377772a63ab859535798a99`,
local branch `audit/agent-b-b14-output`. Whitelist: только семь roots задания.
B14.01/02 historical handoffs остаются историей, UI/SQL/native integration не входят.

## Hardening R1/R2

Workflow сохраняет максимум unresolved artifact/destination одного элемента.
Failed/TimedOut cleanup останавливает текущий batch и quarantine запрещает новые
acquire. Explicit RecoverCleanupAsync повторяет только idempotent release под
независимыми deadlines; каждый успешно освобождённый lease удаляется из quarantine.
Close/Dispose отменяет и дожидается текущего owned batch/recovery, затем пробует
cleanup. Неосвобождённый ресурс остаётся в closed quarantine: disposal failure
не является разрешением забыть owner или создать новый для обхода ограничений.
Admission/state transitions защищены коротким lock, I/O внутри lock отсутствует.

Все ProtocolViolation (в publication или workflow diagnostic) останавливают batch,
включая prepublication отказы портов и mismatched bindings. Known no-effect остаётся
Failed, подтверждённый Published сохраняется. Factories не допускают Cancelled с
DiskFull, Skipped с RightsDenied и Unknown без commit/protocol ambiguity.

## Technical bridge и lifetime

Infrastructure предоставляет finished-file borrow: trusted owner передаёт **уже
открытый read-only pinned FileStream**, точный preparation/length и callback release
удержания своего source owner. Нельзя передать arbitrary UI path. Publisher принимает
только этот technical lease и использует тот же handle; replacement descriptor не
меняет bytes. FileStream и hold освобождаются независимо/идемпотентно; при failure
владелец остаётся доступен workflow recovery. Ни source, ни editor не удаляются.
Local leases и archive leases создаются разными trusted constructor seams;
archive admission — декларация существующего audit/mark owner, не SQL proof.

Read-only B12: IEditingArtifactLease несёт Id/pages/Bytes/Sha256 и DisposeAsync,
но не byte handle/pin API; ProcessEditingArtifactProvider.Output использует private
ArtifactLease readers/targets. B13 ProcessDocumentSaveArtifactStore предоставляет
internal ResolveForStaging/VerifyAsync, но derived path сам по себе не hold.
Без изменения этих owners production bridge остаётся named gate. Tests создают
private finished synthetic file, открывают read handle и передают его bridge;
это действующая транспортная композиция, не новый artifact store/renderer.

Destination registry: максимум 32 registrations, explicit asynchronous close,
opaque ID -> trusted local directory. Active lease удерживает registration; close
исключает новые acquire и дожидается своих reservations, ничего не удаляет.
Поддержка: Windows, fixed local volume, обычный directory, owner явно подтверждает
local unsynced location. UNC/network/removable/reparse directories отвергаются,
cloud-synced location без подтверждения owner не принимается. Target directory
должен оставаться под контролем trusted owner; hostile replacement directory не
входит в данный process-local contract, повторные проверки ловят observed loss.

## Publisher и budgets

Owned off-context async executor: 2 workers, bounded admission 8 jobs, без очереди
retry/без Task.Run для каждой операции. Один owned pump на worker допускает
unavoidable synchronous metadata/rename/delete/open; async file copy использует
настоящие async streams. Каждый executor job имеет собственный cooperative 2 min
deadline, даже без workflow. Все jobs наблюдаемы и drained при close, cooperative native
timeouts честно не названы принудительным kill произвольного local kernel call.

Окончательное lifecycle уточнение (06.10.2026): registration close ждёт holds до
30 s; при timeout оставляет закрытый ID и explicit CleanupRequired. Publisher
Dispose при transferred unresolved leases **отказывает**, сохраняя executor для
reconcile/cleanup; после их освобождения повторный Dispose drains jobs. Он не
должен ждать бесконечно неизвестного внешнего release и не забывает leases.

Publisher: максимум 2 transferred destination leases одновременно; max artifact
2 GiB, staging budget 4 GiB, collision probes 4096, buffer 64 KiB на publication.
Отказ budget — typed CapacityExceeded, никакого silent truncation. Staging создаётся
CreateNew в том же directory под private random name, final никогда не Create/overwrite.
Exact stream length проверяется и на short, и на extra data. После FlushAsync/close
staging выбирается candidate, вызывается guard, выполняется no-overwrite File.Move.
Collision retry заново наблюдает candidate и вызывает guard. Directory/links тоже
occupied; Windows case-insensitive semantics проверяются настоящей ОС.
Guard refusal сохраняет issue; до commit отмена/timeout known no-effect, после
confirmed rename Published не заменяется Cancelled. Unexpected commit exception
не скрывается: Unknown лишь если нельзя доказать отсутствие эффекта, с bounded
attempt metadata до explicit reconciliation. Нет автоматического replay и нет
File.Exists-only reconciliation. Local known faults классифицируются по exception
типу/HResult, не raw Message. Узкие injected fault/collision hooks остаются opt-in.

Windows policy в Infrastructure: invalid/reserved/control chars, trailing dot/space,
component <=255, conservative complete path <=240. Long paths за пределом gate,
без silent repair/cut. Пустое extension, дающее trailing dot, явно UnsupportedName.
Automatic projection helper только до plan; valid plan не ремонтировать. Unicode
сохраняется, earlier extension сохраняется, `_copy_N` exact positive decimal.

Cleanup удаляет только exclusive staging этой попытки (не final/source/candidate),
сохраняет reservation до успешного cleanup; recovery не повторяет publication.
Budgets и registrations сохраняются при unresolved release. Unknown metadata
ограничен publisher lease budget; owner должен reconcile явно, а не растить новые
attempts. Неподтверждённый effect не удалять и не replay; отсутствие технически
надёжного evidence оставляет quarantine/gate.

## Проверки после всей логики

Новые tests только DocumentOutput namespace/root: real OutputPlanBuilder fixtures,
workflow R1/R2/guards/cancel/recovery/lifecycle; real filesystem bytes/hash/races,
name policy, faults через узкие seams. Finite barriers вместо Thread.Sleep.
Performance отдельно Category=Performance: 32 MiB / 512 MiB и 1 GiB при запасе,
chunk generation/hash, throughput, allocations, managed/process peaks, counters,
cancellation и multi-writer. Без production SQL/GUI/UNC/real disk-full filling.
Focused format/verify, builds Domain/Application/Infrastructure/solution, новые
suites и указанные existing regressions; exact actual results в validation/performance.
DIV candidates фиксируются здесь для будущего единственного shared DIV до wiring.
