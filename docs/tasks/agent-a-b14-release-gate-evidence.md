# Agent A — B14-IG1: release facts, audit и integration evidence

Дата: 06.10.2026. Ветка: `audit/codex-agent-a-remediation`.
Ориентир: самостоятельный source/audit slice примерно 6–8 часов; не заполнять
время искусственно. B13-FBR принят по
`docs/audits/agent-a-b13-finished-artifact-borrow-review-2026-10-06.md` на
completion `7b22e056a2eac3ec099cf8b8b89b225f1ddd04d0`.

## Результат

Подготовить проверяемый source-backed пакет для четырёх оставшихся production
gates B14: current release facts, archive LogDownload/audit/mark admission,
единственный shared DIV и точное composition ownership. В этом slice **нет
production code или wiring**. Нельзя создавать duplicate DTO/registry/SQL reader,
переносить B files, менять server-visible access pattern или объявлять B active.

Итог должен позволить координатору выдать узкое executable implementation task
без догадок. Если текущие owners не дают безопасный контракт, результатом является
конкретный blocker с exact source/reproduction/недостающим owner, а не новый store,
simulator success или invented API.

## 0. Начало и точные pins

1. Получи updates только своей origin branch обычным fast-forward/merge. Прочитай
   AGENTS, branch workflow, START-HERE, coordination-state, accepted B13-FBR review,
   текущий task и git status. Запиши starting и assignment SHA.
2. Legacy read-only pins:
   - main `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`;
   - Data `e04c55a34e04b207020138eadbacd9336fee0159`;
   - Document `cde65781b44a50b6abeef150baec2e23688e6cbd`.
3. B read-only pins:
   - accepted B14.03-C1 `25dc81831cf1a670d4563da38574d349ee3b102a`;
   - coordination HEAD `a3ab6145f55707af61c564f5ec096527e3ee6609`;
   - integration guide, `DiskOutputPorts.cs`, `DiskOutputWorkflow.cs`,
     `FinishedDiskOutputArtifact.cs`, planning legacy analysis и
     `document-output-disk/decision-candidates.md`.
4. Current A sources читать как owners, не как разрешение менять их:
   `DocumentReadContext`, `DocumentReadSql`, `SqlDocumentContentReader`,
   `DocumentEditingAccessService`, editing/session registries, B13 save owner,
   B13-FBR borrow seam, DataAccess executor contracts и startup composition.

До любых edits создай
`docs/features/agent-a-b14-release-gate-evidence-assignment.md` с таблицей
source → exact behavior → current owner → missing seam → proposed owner → proof.

## 1. Whitelist

Исполнителю разрешено менять только:

- `docs/features/agent-a-b14-release-gate-evidence-assignment.md`;
- `docs/features/agent-a-b14-release-gate-evidence-validation.md`;
- `docs/legacy-divergences.md` — только новые source-backed B14 decisions после
  свежей проверки последнего DIV ID, без переписывания прежних записей;
- `docs/audits/agent-a-b14-release-gate-evidence-handoff.md`.

Все `src/`, `tests/`, `tools/`, project/package/config/schema files read-only.
Coordinator-owned AGENTS/START-HERE/tasks/state/reviews read-only.

Семь Agent B roots абсолютно read-only:
`src/DocView.Domain/DocumentOutput/`, `src/DocView.Application/DocumentOutput/`,
`src/DocView.Infrastructure/DocumentOutput/`, `tests/DocView.Tests/DocumentOutput/`,
`docs/features/document-output-planning/`, `docs/features/document-output-disk/`,
`docs/features/document-output-filesystem/`.

Никакого merge/rebase/cherry-pick/import B, даже для локальной компиляции. GitHub
source читать по pinned SHA. Не создавать bridge, interfaces, SQL, tests, scripts
или пустой B handoff в этом задании.

## 2. Current release facts — доказать контракт, не изобрести его

### Archive source

Сопоставь с точными строками/methods:

- legacy Data `DALC/Documents/SendRightsHolder.cs`: independent bit flags
  Email=1, Download=2, Print=4, current/all cache, Min/Max semantics;
- legacy Data `DocumentDALC.GetSendRightForAnyDocument` и single-document route:
  parameterized scalar call
  `dbo.fn_ПраваНаОтправкуДокументаИзАрхива(@КодДокумента)`; null означает
  unsaved source, positive ID — archive document;
- current `DocumentReadSql.For(context, ...)` и `SqlDocumentContentReader.ReadAsync`:
  exact origin visibility plus full bounded document/image metadata;
- current edit/session owner: где живут exact archive origin, image ID,
  `DocumentImageMetadata`, graph/editing revision, artifact leases и invalidation.

Зафиксируй минимальную последовательность last-moment observation для одного exact
archive plan item: source identity, current origin visibility, exact image facts,
content-version owner, editing revision owner, Download right и exact-option
support. Отдели DB fact от client-owned ContentVersion и graph revision. Нельзя
называть ModifiedAt/SavedAt/creation time rowversion, lock или release capability.

Определи, существует ли уже один owner, который может дать все эти факты. Если
нет — укажи exact composition adapter и inputs, но не создавай новый registry/API.
Каждый read должен использовать уже существующий server-visible pattern. Любой
дополнительный SELECT/view/function call, batch cache или fake optimistic token —
blocker до отдельного задания.

### Local sources

Отдельно сопоставь FreeFile, ImageFolder, ScanFolder и FaxFolder:

- disk-image folder в legacy получает All;
- fax/scan и другие unsaved paths должны быть подтверждены exact source, а не
  объединены по догадке; legacy null call сам по себе не доказывает file lifetime;
- availability/version должны идти из existing local registration/acquisition
  owner и physical seal, без path comparison/reopen;
- local output не получает synthetic archive Doc/Image IDs, LogDownload или mark.

Если current A branch не имеет нужного local owner для любого provenance, запиши
отдельный named gate и не проектируй универсальную successful fallback.

### Required output

В assignment/validation нужна таблица для каждого source variant:

| Fact | Exact owner/read | Freshness/invalidation | B mapping | Failure |
| --- | --- | --- | --- | --- |

`IDiskOutputReleaseFacts.ReadAsync` должен в будущем вернуть ровно одну fresh row
для exact item либо typed unavailable/timed-out outcome. Empty successful set,
captured-right fallback, stale cache или unrelated transport aggregate запрещены.
Guard остаётся observation, не DB lock/transaction/CAS.

## 3. Archive audit/admission и mark

Проверь и зафиксируй без кода:

- Data `LogDownloadDALC.Log`: `logSaveDisk`, ровно пять client insert targets —
  `КодДокумента`, `КодИзображенияДокумента`, `СетевоеИмяКомпьютера`, `Путь`,
  `ПричинаСохранения`; положительный `SCOPE_IDENTITY()` — admission ID;
- `КодСотрудника` и `ВремяСохранения` остаются server-owned; клиент их не пишет;
- Document `CreateDownloadControl.MakeDownloadTask`: audit до mark/file output;
  отрицательный LogId блокирует output, не компенсируется delete;
- `ImageToSendLogParameters.BuildMark`: positive LogId, image ID, current employee
  identity и Disk postfix `#D`; не объявлять current employee field client write;
- raw reason/path/machine projection: точный existing source, длины/normalization/
  privacy и кто их захватывает. Не подменять final destination логическим именем;
- local source branch не вызывает LogDownload и не получает archive mark.

Опиши future `DiskArchivePreparation(DocumentId, ImageId, LogDownloadId)` admission:
кто выполняет existing audit, кто готовит marked bytes, когда выдаётся finished
borrow и что происходит при audit success + preparation/publication failure.
Нельзя двигать audit после publish, удалять audit как compensation, повторять его
автоматически после Unknown или выдавать positive ID без фактической записи.

Не реализовывать SQL. Guarded SQL stand допускается только для read-only проверки
существования/return-mask exact legacy function через уже разрешённый стендовый
механизм; не выводить реальные IDs/имена/paths и не писать `logSaveDisk`. Если такой
read-only probe недоступен, обозначить runtime evidence BLOCKED, source contract не
подменять synthetic result.

## 4. Единственный DIV registry

После source audit добавь в `docs/legacy-divergences.md` минимальное число новых
последовательных DIV entries, консолидируя связанные решения, а не по записи на
каждый test. Обязательно покрыть:

1. audit-before-output, отсутствие local audit и no compensation/replay;
2. staged confirmed no-overwrite publication, CopyName policy и отказ от legacy
   false success/direct truncation;
3. ordered partial batch: known failure может продолжить, Unknown/protocol/cleanup
   uncertainty останавливает later items; опубликованные targets не откатываются;
4. cooperative cancellation до commit и сохранение Published после подтверждения;
5. Windows name projection: automatic repair до plan, custom input не молча
   repair/truncate; platform adapter проверяет reserved/trailing/path constraints;
6. last-moment fresh facts как повторное observation, не permission token/DB lock.

Для каждого DIV: точный legacy source/gitlink/lines, решение, наблюдаемое отличие,
последствия, DataAccess/server-pattern boundary и named tests/gates. Не объявлять
UNC/cloud/removable/long-path/hostile ancestor/crash durability или production
parity. Существующие DIV не перенумеровывать и не переписывать.

## 5. Composition ownership plan

Зафиксируй будущий runtime graph без implementation:

- кто владеет source selection/current facts handle;
- кто вызывает existing audit/mark preparation;
- как B13-FBR handle/hold передаётся B `FinishedDiskOutputArtifact`;
- кто создаёт один `DiskOutputWorkflow`, publisher registration и cleanup owner;
- release order для source handle, hold, destination reservation, quarantine /
  reconciliation и owner close;
- exact files/roots, которые потребуются A и B, с нулём одновременных writers;
- отдельные local/archive paths и где local no-audit enforced;
- что остаётся named gate: native SQL2008R2, real archive mark fidelity, startup/UI,
  fresh-process recovery, unsupported destination classes и production deployment.

Предложи **два последовательных будущих implementation tasks** с непересекающимися
whitelists: сначала A-owned facts/audit/bridge composition prerequisite, затем B
activation внутри его семи roots. Это план для coordinator review, не разрешение
исполнителю начинать их.

## 6. Validation и handoff

В `docs/features/agent-a-b14-release-gate-evidence-validation.md` запиши:

- exact GitHub/local source paths, pinned SHAs/gitlinks, method/line ranges и
  декодировку файлов;
- current-owner mapping с точными signatures/types, без invented APIs;
- что проверено source audit, что выполнено read-only на SQL stand, что blocked;
- server-visible reads/writes before/after — ожидаемый diff должен быть ZERO;
- changed-file/whitelist check, seven B roots/coordinator/source/tests/tools = 0;
- links/checksum на все новые DIV entries и отсутствие duplicate registry;
- unresolved questions как named gates с владельцем и acceptance evidence.

Expected handoff:
`docs/audits/agent-a-b14-release-gate-evidence-handoff.md`.

Handoff должен содержать task/assignment/starting/final SHAs, exact four changed
docs, concise decision table, proposed future whitelists, source/runtime provenance
и явное утверждение: production code/B activation не выполнялись.

DoD: coordinator получает доказанный exact read/audit/mark contract, shared DIV
decisions и composition ownership, достаточные для узкого следующего task; либо
получает точный blocker вместо выдуманного контракта. Не требуется build/full test
для docs-only slice; `git diff --check`, links/plan validator и scope check
обязательны. Обычный push только своей ветки, no force/main/tags/submodules.
После handoff ждать review и не начинать предложенные implementation tasks.

