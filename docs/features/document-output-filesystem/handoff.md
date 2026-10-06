# Agent B — B14.03 completion handoff

Статус: **COMPLETE — isolated local slice**, 06.10.2026. R1/R2 исправлены;
concrete Windows publisher исполняется; mandatory новые tests и measurements
выполнены. Production integration/parity отдельно gated, не объявлена выполненной.

Task: [`docs/tasks/second-agent-b14-filesystem-hardening-8h.md`](../../tasks/second-agent-b14-filesystem-hardening-8h.md).
Исходный assignment / actual starting SHA:
`03f9c6465528a5dc0377772a63ab859535798a99`.
Local branch: `audit/agent-b-b14-output`.
Единственный publish target: `origin/audit/codex-agent-b-b14-output`.
Последняя инструкция пользователя: publish только после полного completion,
затем poll своей ветки каждые пять минут и получать новое задание из START-HERE.
Служебные coordination state/task files исполнитель не изменял.

## Commit chain / completion SHA

| SHA | Содержание |
| --- | --- |
| `3d29d5aacb38c87d82c92004bc5beab16dbdaa50` | Контракт до кода, budgets и recovery assignment |
| `17374187e41debfaa90f9d68a41f24a244e8ec07` | Domain/Application R1/R2 hardening, quarantine/recover/close |
| `c9d6df0e9fb6518b34ee486f3cdb4e3eec51fb46` | Concrete bounded local publisher/finished handle bridge/native identity cleanup |
| `c104f029252276f7ed31ac118f94f87c0ceccfd5` | Новые tests, measurements, validation, matrices/integration/candidates |
| `2644c5676354f53eab568bb7274b9b7892782c5a` | Обычный merge updates **своей** origin branch, сохраняет истории |
| Commit adding this handoff | Финальная передача и уточнение scope evidence в validation |

Completion/final SHA — commit, добавивший этот handoff (не parent, не старый
B14.02 handoff). Самоссылочный literal hash в собственном содержимом commit
не записываем: exact SHA воспроизводимо получить и сопоставить с remote:

```powershell
git log -1 --format='%H' -- docs/features/document-output-filesystem/handoff.md
git rev-parse HEAD
git ls-remote --heads origin refs/heads/audit/codex-agent-b-b14-output
```

Exact final published SHA передаётся вместе с сообщением об окончании. Никакого
force/rebase/history rewrite, push tags/другой ветки или work другого агента.
Здесь промежуточные собственные commits до завершения не публиковались.

## R1 / R2 dispositions

**R1 CLOSED.** Cleanup Failed/TimedOut не допускает следующий item или следующий
batch. Retain максимум artifact и destination текущего item; successful release
не повторяется. `RecoverCleanupAsync` пытается только независимые idempotent
releases с finite tokens. Повторный recovery/Execute/Close сериализован; Close
закрывает admission, отменяет и await фактическую owned operation. Failed Dispose
оставляет ClosedQuarantined, доступный explicit recovery; новый owner не является
обходом. Confirmed Published сохранён независимо от cleanup. Contract regressions,
real publisher cleanup/readonly deletion и ten-repeat counters PASS.

**R2 CLOSED.** Все ProtocolViolation diagnostics стопят batch, включая prepublication
port refusal/null/binding/length. Known no-effect остаётся Failed; malformed
publisher receipt — Unknown ProtocolViolation; duplicate publication ID или
корректный Published без final guard сохраняет effect + WorkflowIssue и stop.
Outcome factories отвергают противоречивые status/issue. Receipt corpus включает
wrong IDs/length/name, copy_0/leading zero/negative/overflow и foreign basename.
Named regression evidence в [validation](validation.md), 0 FAIL/SKIP.

## Результат / public API

Существующий OutputPlanBuilder/OutputPlanReview переиспользован, нового planner,
rights engine или page graph нет. Domain/Application не получили OS/byte API.
Domain добавляет CleanupRequired/OwnerClosed/CapacityExceeded/UnsupportedName,
owner state/recovery result и строгие outcome combinations. Application workflow
стал partial/IAsyncDisposable, добавляет State/RecoverCleanupAsync/CloseAsync;
preparation refusal также валидирует комбинацию status/issue.

Infrastructure `LocalDiskOutputPublisher` регистрирует explicit trusted unsynced
fixed local directory, принимает technical `FinishedDiskOutputArtifact` already-open
read-only handle + existing owner hold, streams staging bounded chunks, проверяет
short/extra bytes, flush/close, final guard, no-overwrite move. Collision retry зовёт
guard заново. Результат — exact receipt; отсутствие File.Exists success/overwrite.
Metadata/native calls выполняются off caller context; async copy настоящий.
Cleanup удаляет только owned staging через verified Windows FileID/native handle,
не final/source/foreign replacement. Source descriptor replacement не меняет
исходный pinned handle. Explicit ReconcileAsync uses pinned volume/file identity
и streamed SHA256; Unknown не retry/replay, old batch не переписывается.

Budgets: registrations32, destination leases2, executor2 pumps/8 admitted jobs,
buffer64KiB, artifact2GiB, totalstaging4GiB, probes4096. Cooperative job/workflow2min,
release15s default; registration close30s. Exceeded resources — typed refusal,
не silent allocation/truncation. Publisher Dispose отказывает active unresolved
leases и остаётся доступен для reconcile/cleanup, retry после освобождения drains
jobs. Native local kernel call не называется forcibly interruptible.

Windows names: reserved/control/invalid/trailing dot-space refused, component255 /
targetpath240 / registrationpath200; automatic projection до plan, custom не repair.
Unicode/earlier extension/index сохранены. UNC/network/cloud-unconfirmed/reparse
root/removable/long paths явно gated. Candidate directory/junction occupied.
Owner контролирует destination namespace/ancestors, hostile directory replacement
вне contract; process-local reconciliation не power-loss/crash durability.

Минимальная композиция, ownership/recovery/state table и archive/current-facts
requirements: [integration-guide.md](integration-guide.md). Feature READMEs обновлены.
Legacy differences переданы только [candidates](decision-candidates.md) для записи
А в единственный shared DIV **до** production wiring; shared DIV не менялся.

## Проверки / actual results

- Focused `dotnet format` и `--verify-no-changes`: PASS, собственные changed/new .cs
  Domain/Application/Infrastructure/test roots; без постороннего форматирования.
- Domain, Application, Infrastructure Release `--no-restore` builds: каждый
  PASS, 0 warnings/errors. Final full solution Release `--no-restore -m:1`: PASS,
  0 warnings/errors (последующие source изменения — XML comment only).
- New `FullyQualifiedName~DocView.Tests.DocumentOutput&Category!=Performance`:
  **132 discovered/executed/PASS, 0 FAIL/SKIP**, duration1s без startup.
- Existing Architecture/MVVM/DocumentEditingState/DocumentEditingSession/
  EditorDisplayGeometry combined filter: **63 discovered/executed/PASS, 0 FAIL/SKIP**.
- New Performance filter: **2 discovered/executed/PASS, 0 FAIL/SKIP**. Реальные
  32/512MiB/1GiB files, full reopened SHA256 и counters; finite owned sampler/jobs.
- 1GiB execute+cleanup 2,752.3499ms, 372.0457MiB/s; sampled managed delta1,378,944B,
  allocations1,357,872B, working set sampled peak104,288,256B. Cancellation512MiB
  после1MiB copy: cleanup26.6664ms. Concurrent2×32MiB:119.5469ms, finalguards3.
  [performance.md](performance.md) содержит все sizes/metrics/method/limits,
  warm VM page cache не production throughput guarantee.
- Real OS evidence: NTFS copy/rename/hash, occupied case/file/directory/locked
  file/junction, read handle failure, readonly staging deletion, source descriptor
  replacement, FileID foreign replacement protection, 4 independent writers.
  DiskFull/AccessDenied/Locked mid-copy и lost commit ack — **injected**. Нет
  disk filling/ACL changes/real UNC claim. Full case/method mapping в validation.
- `git diff --check`: PASS; zero-test/global SKIP не используется.

Все reproduction commands находятся в [validation.md](validation.md).
Schema/column guards, SQL stand/production, GUI/mail/print/scanner, real documents,
extra package/project references не использовались. Temporary files только private
fixture root и owned processes, файлы/логи/credentials не коммитились.

## Files / whitelist evidence

Собственный результат: **28 files в семи разрешённых roots**, включая final handoff:

| Root | Files |
| --- | --- |
| src/DocView.Domain/DocumentOutput/ | DiskOutputReceipt.cs, README.md |
| src/DocView.Application/DocumentOutput/ | DiskOutputPorts.cs, DiskOutputWorkflow.cs, DiskOutputWorkflow.Lifetime.cs, README.md |
| src/DocView.Infrastructure/DocumentOutput/ | BoundedDiskOutputExecutor.cs, FinishedDiskOutputArtifact.cs, LocalDiskOutputContracts.cs, LocalDiskOutputPublisher.cs, LocalDiskOutputPublisher.Publication.cs, WindowsDiskOutputIdentity.cs, README.md |
| tests/DocView.Tests/DocumentOutput/ | OutputFixtures.cs, OutputPlanTests.cs, DiskOutputWorkflowTests.cs, FilesystemFixture.cs, LocalDiskOutputTests.cs, LocalDiskOutputTests.Ownership.cs, OutputPerformanceTests.cs |
| docs/features/document-output-planning/ | acceptance-matrix.md |
| docs/features/document-output-disk/ | acceptance-matrix.md |
| docs/features/document-output-filesystem/ | implementation-assignment.md, validation.md, performance.md, integration-guide.md, decision-candidates.md, handoff.md |

В полном `git diff --name-only 03f9c64...HEAD` также присутствуют **8 incoming
instruction/state files координатора** из `e9580a1b646675ef98c5c9780579edb9817cf8fc`
и `2eac9c8a5cd6e8d9bae2dd2a5b7f29b2cffbe3b2`: AGENTS.md, оба agent-b prompts,
docs/tasks/agent-branch-workflow.md, coordination-state.json, и три second-agent
B14 task files. Это принятие updates собственной origin branch, не изменения
этих файлов исполнителем. Чтобы проверить именно свой whitelist diff:

```powershell
git status --short --branch
git diff --check
git diff --name-only 03f9c6465528a5dc0377772a63ab859535798a99...HEAD
git diff --name-only 2eac9c8a5cd6e8d9bae2dd2a5b7f29b2cffbe3b2...HEAD
git diff --check 2eac9c8a5cd6e8d9bae2dd2a5b7f29b2cffbe3b2...HEAD
```

## Оставшиеся production gates для А

1. B12/B13 нет public borrow-reader/hold seam: IEditingArtifactLease metadata не
   byte reader; private provider/ResolveForStaging path не pin. Маленький trusted
   seam существующего owner и его lifecycle tests, без второго artifact store.
2. Реальные facts/rights/support/source pin и legacy LogDownload-before-mark/output.
   Исходные пять client targets doc/image/computer/path/reason; server-owned
   employee/time не присваивать. Local no-audit. Synthetic admission не SQL proof.
3. Native TIFF/PDF selected/order/crop/colour/annotations/archive mark preparation
   и reopened fidelity на выделенных fixtures; текущий transport копирует finished bytes.
4. Production UI/startup composition и supervised GUI, без whole-file UI buffers;
   candidates в shared DIV до wiring. UNC/cloud/crash/hostile namespace/long paths
   требуют отдельного достоверного contract и задания, сейчас не поддержаны.

Эти ограничения не блокируют завершённый B14.03 local slice. Переход к B15/B16,
B13 integration или файлам А не выполнялся. После публикации ждём новое задание
в собственной ветке, не выбираем его из чужой ветки/общего прогресса.
