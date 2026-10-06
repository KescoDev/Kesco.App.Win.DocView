# Agent A — B13-FBR: finished artifact borrow seam

Дата: 06.10.2026. Ветка: `audit/codex-agent-a-remediation`.
Ориентир: самостоятельный законченный slice примерно 6–8 часов; DoD важнее
времени. Предыдущий B13-RD принят в
`docs/audits/agent-a-b13-recovery-desktop-review-2026-10-06.md` на completion
`f68a1e9186335a20929c787ff2264a4f0f7d1d53`.

## Результат

Добавить в существующий A-owned B13 artifact owner узкий internal seam, который
передаёт trusted infrastructure consumer уже открытый async read-only handle
точного finished artifact вместе с exact length и отдельным owner hold/release.
Этот slice предоставляет только доказанный lifetime primitive для будущей B14
интеграции. Он не подключает Agent B code, filesystem publisher, UI/startup,
release-facts, audit/mark SQL или production output route.

## 0. Контекст и фиксированные источники

1. Получи updates только своей origin branch обычным fast-forward/merge. Прочитай
   AGENTS, branch workflow, START-HERE, coordination-state и это задание; запиши
   starting SHA и assignment SHA. Coordinator-owned files не менять.
2. Прочитай accepted review B13-RD, B13 save artifact contracts и ownership code:
   - `ProcessEditingArtifactProvider.Output.cs` создаёт sealed guarded output;
   - `ProcessEditingArtifactProvider.Save.cs` уже проверяет exact token/format/
     pages/bytes/hash и удерживает `ArtifactLease` reader gate для durable copy;
   - private `ArtifactLease` в `ProcessEditingArtifactProvider.cs` владеет guard,
     `ReaderLifetime`, `EnterReaderAsync`/`ExitReader` и observed cleanup;
   - `DocumentSaveArtifact` — exact descriptor существующего B13 result.
3. Прочитай B14 contract только как read-only source:
   - accepted B completion `25dc81831cf1a670d4563da38574d349ee3b102a`;
   - current B coordination HEAD `a3ab6145f55707af61c564f5ec096527e3ee6609`;
   - `docs/features/document-output-filesystem/integration-guide.md`;
   - `DiskOutputPorts.cs` и `FinishedDiskOutputArtifact.cs` в B branch.
   B требует already-open pinned `FileStream`, exact length и release callback;
   path reopen, `ReadAllBytes` и duplicate artifact store запрещены.
4. До product code зафиксируй API/state/lifetime в новом
   `docs/features/agent-a-b13-finished-artifact-borrow-assignment.md`.

Legacy server pattern не меняется: baseline
`cda8bc4eb27e7c72189ed40781b1d10cbebf1537`, Data gitlink
`e04c55a34e04b207020138eadbacd9336fee0159`, Document gitlink
`cde65781b44a50b6abeef150baec2e23688e6cbd`. Этот technical seam не выполняет
LogDownload, mark/output SQL или legacy optional follow-ups и не снимает их gates.

## 1. Whitelist

Разрешено менять только:

- `src/DocView.Infrastructure/ProcessEditingArtifactProvider/ProcessEditingArtifactProvider.Borrow.cs` — новый partial с exact validation/acquire;
- `src/DocView.Infrastructure/ProcessEditingArtifactProvider/ProcessEditingArtifactProvider.Save.cs` — только extraction/reuse exact artifact validation, без изменения retain protocol;
- `src/DocView.Infrastructure/DocumentSave/FinishedDocumentSaveArtifactBorrow.cs` — новый internal one-shot transfer/hold owner;
- `tests/DocView.Tests/DocumentSaveArtifactBorrowTests.cs` — новый focused suite;
- `docs/features/agent-a-b13-finished-artifact-borrow-assignment.md`;
- `docs/features/agent-a-b13-finished-artifact-borrow-validation.md`;
- `docs/audits/agent-a-b13-finished-artifact-borrow-handoff.md`.

`ProcessEditingArtifactProvider.cs`, Application/Domain contracts,
`ProcessDocumentSaveArtifactStore`, save coordinator/runtime/UI, Imaging/worker,
projects/packages и общие test utilities read-only.

Абсолютно read-only семь Agent B roots:
`src/DocView.Domain/DocumentOutput/`, `src/DocView.Application/DocumentOutput/`,
`src/DocView.Infrastructure/DocumentOutput/`, `tests/DocView.Tests/DocumentOutput/`,
`docs/features/document-output-planning/`, `docs/features/document-output-disk/`,
`docs/features/document-output-filesystem/`. Не импортировать/cherry-pick/merge B.

## 2. Contract до implementation

Опиши и реализуй один existing-owner contract со следующими обязательствами:

- вход — exact current `DocumentSaveArtifact`; owner под `resourcesSync` проверяет
  token, format, pages, bytes и SHA-256 против своей зарегистрированной sealed
  output lease и target; чужой provider/stale/released/mismatched descriptor
  отказывается до transfer;
- owner сначала получает existing `ArtifactLease` reader registration, затем в
  своём private scope открывает точный target как asynchronous, seekable,
  read-only `FileStream` без write sharing; consumer никогда не получает path и
  никогда сам не открывает файл по descriptor;
- actual handle length после открытия равна descriptor/lease bytes, position = 0;
  mismatch закрывает handle и освобождает reader hold без transfer;
- successful acquire возвращает internal one-shot transfer object: handle,
  exact positive length и release callback/эквивалентный owner-hold primitive,
  достаточные для будущего `FinishedDiskOutputArtifact.BorrowLocal/BorrowArchive`;
- constructor/acquire failure transfers nothing. После единственного успешного
  transfer consumer владеет handle; source owner сохраняет reader hold до явного
  release и не удаляет/replaces source за спиной consumer;
- release handle и release owner hold — независимые наблюдаемые steps. Повторный
  release idempotent; failure одного не пропускает попытку второго; retry не
  создаёт новый borrow и не удаляет published target/source;
- cancellation до transfer освобождает всё. Provider/lease disposal после
  transfer ждёт reader hold и не удаляет source раньше release; никаких detached
  tasks, финализаторов, timers, sync-over-async или unbounded waits;
- metadata properties не выполняют I/O. API не возвращает path, byte[], raw
  exception, logger content, DB authority или permission capability;
- одна lease допускает не более одного active finished borrow. Concurrent/late
  acquire имеет bounded deterministic outcome; нельзя deadlock с provider close,
  `RetainSaveArtifactAsync` или existing render/save readers.

Не изобретай второй store, durable ledger или новый artifact lifecycle. Не меняй
существующий B13 retain/recovery protocol. Если exact owner lifetime не может
безопасно пережить будущую publication с текущими gates, зафиксируй blocker и
reproduction вместо path/full-buffer fallback.

## 3. Implementation и ownership details

1. Новый partial должен переиспользовать exact validation semantics existing
   `RetainSaveArtifactAsync`; не допускай расхождения двух manual predicates.
   Вынеси только этот predicate в private helper нового partial и вызови его из
   existing `Save.cs`; durable-copy behavior, timeout, worker request и cleanup
   должны остаться семантически неизменными.
2. Открытие/metadata I/O выполняй off caller/UI context и под finite caller token.
   Не удерживай `resourcesSync` во время filesystem I/O или await.
3. Reader gate берётся до private open и остаётся у borrow owner после transfer.
   Каждый pre-transfer exit path должен закрыть FileStream и вызвать `ExitReader`
   ровно один раз.
4. One-shot transfer должен атомарно отделять pre-transfer cleanup от consumer
   ownership. Dispose/release до и после transfer не должны double-close/double-exit.
5. Будущий B bridge должен суметь получить handle/length/release без reflection,
   path или доступа к private coordinator. Не добавляй ссылку A → B contracts в
   этой ветке; это отдельная последующая integration activation.

## 4. Проверки

Новые meaningful tests писать после implementation логики.

Focused portable/Windows-capable suite должен включать:

- exact happy path: actual prepared output, async read-only handle, length,
  position, streamed SHA-256 совпадают; никаких byte[]/path APIs;
- wrong token, foreign provider, wrong format/pages/bytes/hash, released lease,
  closed provider: refusal before transfer и ноль leaked holds/handles;
- cancellation before gate, while waiting and during private open; observed drain;
- second/concurrent acquire, double transfer, double release, release-before-transfer;
- consumer copy/read failure: handle close и hold release independently attempted;
- lease/provider Dispose during active borrow waits; source remains readable until
  release, then existing cleanup completes exactly once;
- rename/replace/delete attempt после open не меняет identity/bytes borrowed
  handle; если платформа не поддерживает exact assertion, честный named SKIP/
  blocker, не synthetic PASS;
- coexistence with existing `RetainSaveArtifactAsync`/reader and close ordering,
  без deadlock и без изменения durable B13 artifact;
- bounded large-artifact streamed read с маленьким buffer; тест не должен сам
  использовать `ReadAllBytes` или доказывать memory только по размеру fixture.

После логики: focused format/verify changed C#, Release build solution, новый
suite плюс existing editing-output/save artifact/lifetime/ownership/architecture
regressions. Затем один full unfiltered `DocView.Tests` с доступными существующими
opt-ins и native supervisor. Не симулировать недоступные Windows/SQL/GUI проверки.
Записать discovered/executed/PASS/FAIL/SKIP, exit и supervisor outcome; первый
failure не скрывать последующим green rerun. `git diff --check`, plan validator,
семь B roots и coordinator files = 0.

## 5. Handoff / Definition of done

Ожидается `docs/audits/agent-a-b13-finished-artifact-borrow-handoff.md`:

- task/assignment/starting/code-validation SHAs и commits;
- exact changed files и публично отсутствующие/private internal API signatures;
- state/lifetime/ownership table, transfer point и каждый cleanup outcome;
- source-backed mapping к existing A owner и pinned B integration requirements;
- case → named test → actual result; independent local checks отдельно от
  blocked/self-reported external evidence;
- evidence exact handle length/hash/identity, close ordering, no full buffering,
  no path exposure, no second store, no B/source/schema/server-pattern changes;
- exact remaining prerequisites: current release facts, audit/mark admission,
  shared DIV/composition ownership и отдельная B activation всё ещё gates.

DoD: existing A owner отдаёт ровно один already-open immutable finished-byte
borrow с exact length и observable hold release; races/cancellation/close не
дают early delete, leak или duplicate transfer; relevant/full regressions green
либо named acceptance blocker. Это не acceptance production B14 wiring.

Обычный push только своей ветки, без force/main/tags/submodule/deployment. После
final handoff проверить remote SHA и ждать coordinator review; не начинать B14,
release-facts, SQL/audit или следующий migration slice самостоятельно.
