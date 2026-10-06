# B14-IG1 — задание source audit до изменений

Task: `docs/tasks/agent-a-b14-release-gate-evidence.md`.
Starting/assignment SHA: `76cf762c98a21adbb3c72c14d745b0b35bd6c31d`.
Принятый B13-FBR completion: `7b22e056a2eac3ec099cf8b8b89b225f1ddd04d0`,
code pin `8b4589cae62bf8b0de27d791307d814c65baadb6`.

## Границы и provenance

Docs-only: ровно этот assignment, validation, A handoff и append-only новые
source-backed B14 записи в единственном `docs/legacy-divergences.md`.
Все src/tests/tools/config/schema, семь B roots и coordinator files read-only.
Без implementation/wiring/interfaces/registry/SQL/scripts/tests, B import или
activation. Builds/full tests не нужны для неизменённого кода.

START-HERE и новый task на `76cf762` однозначно назначают B14-IG1. В полученном
`coordination-state.json` ещё сохранён прежний B13-FBR task/assignment и B13-RD
review; файл принадлежит координатору и не исправляется исполнителем. Новый task
и accepted B13-FBR review имеют текущую явную provenance; это metadata mismatch,
не разрешение переисполнить уже принятый этап или менять coordinator state.
Перед финальной публикацией own origin получил coordinator-only commit `53df580`,
исправляющий этот state. Он получен и объединён normal merge `e6af162` без конфликтов;
исполнитель state не редактировал. Source/task/assignment не изменились. Первичная
таблица ниже сохраняет именно стартовые факты, а final provenance описан в handoff.

Legacy read-only: main `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`, Data
`e04c55a34e04b207020138eadbacd9336fee0159`, Document
`cde65781b44a50b6abeef150baec2e23688e6cbd`.
B read-only: accepted `25dc81831cf1a670d4563da38574d349ee3b102a`, coordination
`a3ab6145f55707af61c564f5ec096527e3ee6609`; читать exact GitHub source по SHA,
не current A copies вместо accepted B.

Кодировки проверяются ПО ФАЙЛУ, не предполагаются по всему legacy. Первое чтение
уже показало UTF8 для SendRightsHolder/LogDownloadDALC/CreateDownloadControl/
ImageToSendLogParameters, Windows1251 для DocumentDALC. Strict UTF8 decode или
CP1251 fallback, numbered excerpts; final validation указывает точные ranges.

## Source → behavior → owner → missing seam → proposed owner → proof

Это сохранённый первичный audit worklist, созданный до остальных изменений.
«Проверить» в этой исторической таблице означает исходную задачу чтения,
не implemented API. Окончательный результат находится ниже, в разделе
«Завершённый source audit»; незакрытые integration gates названы отдельно.

| Source | Exact behavior / задача чтения | Current owner | Missing seam | Proposed owner (план) | Proof |
| --- | --- | --- | --- | --- | --- |
| Data SendRightsHolder7–15,19–30,82–87 | Email1/Download2/Print4, Min AND/Max OR; disk-image All, иначе unsaved function | legacy holder/cache | Проверить uncached exact-item rights в A | A provider/admission composition, без aggregate cache authority | Уже прочитано; full callers/functions далее |
| Data DocumentDALC.GetSendRightForAnyDocument | Проверить exact scalar parameter/function, null unsaved/positive archive | legacy DALC | Найти existing A reader или named gate | A provider только по existing server pattern | Numbered CP1251 source / optional guarded read-only stand |
| A DocumentReadSql.For + SqlDocumentContentReader.ReadAsync | Exact captured origin predicates и full bounded catalog | SqlDocumentContentReader/IDocumentContentReader | Не смешать visibility и Download right | A composition existing owners; новых SELECT не проектировать | Уже прочитано; final exact contexts/metadata lines далее |
| A DocumentEditingAccessService.ReadAsync/RecheckAsync | Editing permission/signature/source check, не Download permission | application edit-access service | Exact source/content/client revision owner | Сопоставить session/registry, без duplicate state | Signature/source прочитаны, full session далее |
| A editing/session registries | Найти origin/image/baseline, graph revision/lease/invalidation | Existing session/registry | Проверить один fresh exact-item observation owner | Только future composition adapter inputs, не новый registry/API | Полные call paths далее |
| FreeFile/ImageFolder/ScanFolder/FaxFolder callers | Каждый provenance отдельно: rights, physical lifetime и no-audit | Найти exact legacy/current owner | Отдельный named gate на отсутствующий local owner | Раздельные local scopes, без fake archive IDs | Legacy callers + A acquisition/save scopes далее |
| Data LogDownloadDALC.Log | Exact5 client insert targets, server-owned employee/time, identity | legacy audit DALC | Найти current native audit owner, если отсутствует — gate | A existing-pattern audit/mark preparation | UTF8 exact source далее; никаких runtime writes |
| Document CreateDownloadControl.MakeDownloadTask + ImageToSendLogParameters.BuildMark | Audit-before-mark/output, LogId gate, #D, raw projection | legacy download preparation | Native marked finished-byte owner | A audit/mark/borrow composition только после задания | UTF8 full call path далее |
| A B13-FBR vs pinned B FinishedDiskOutputArtifact | Already-open handle/length/hold constructor-compatible | Existing sealed A owner + accepted B consumer | Не права/mark/admission | A bridge future activation only | Accepted FBR review + pinned B source |
| Pinned B Workflow/Ports/planning/decision-candidates | Partial/Unknown/cancel/naming/cleanup rules | B isolated accepted owner | Shared DIV and activation ownership | Append minimal consolidated DIV + two sequential future task proposals | Exact GitHub refs/read lines далее |

## Порядок работы и обязательный итог

1. Verify pins/branch/scope; прочитать все exact legacy/current A/pinned B sources.
2. Для Archive/FreeFile/ImageFolder/ScanFolder/FaxFolder построить отдельные
   Fact → exact owner/read → freshness/invalidation → B mapping → failure tables.
   ContentVersion и graph revision client-owned; timestamps не rowversion/CAS/lock.
3. Установить full audit-before-mark/output sequence, reason/path/machine/employee
   projection, no local audit, failure/Unknown no compensation/replay.
4. Read-only SQL function probe только existing authorized localhost Developer
   mechanism, без реальных IDs/имён/paths в output и без audit/DDL/schema queries.
   При недоступности — runtime BLOCKED, не simulator PASS.
5. Проверить свежий последний DIV ID (на старте DIV-133), append минимальное число
   последовательных consolidated source-backed решений по шести пунктам task;
   прежний registry prefix побайтно сохранить. Никакого второго registry.
6. Future graph + два последовательных непересекающихся implementation whitelists:
   A prerequisite, затем B activation; никаких действий по этим планам сейчас.
7. Validation: source/ranges/encodings/pins, exact existing API signatures,
   ZERO server-visible read/write change, DIV links/checksums, named gates/provenance.
   diff --check, links/plan validator/scope; docs-only не переисполняет regression.
8. Собственный A handoff, ordinary push только своей ветки после полного результата,
   verify remote SHA, five-minute poll/review; не создавать B handoff/activation.

Если exact current owners не предоставляют нужные права/версию/mark/admission,
результат — конкретный blocker с source/owner/acceptance evidence, а не universal
fallback, новый SELECT/view/function workflow или выдуманный persisted token.

## Завершённый source audit

06.10.2026. Source contract установлен; executable production composition **BLOCKED**.
Сейчас нет одного A owner, который возвращает все поля B `OutputItemFacts`.
Ниже «предлагается» означает следующий отдельный task, а не существующий API.
Точные pins, encodings, numbered ranges и runtime evidence:
[validation](agent-a-b14-release-gate-evidence-validation.md).

| Source | Exact behavior | Existing owner | Missing seam | Proposed owner / proof |
| --- | --- | --- | --- | --- |
| SendRightsHolder7–15,82–88,130–169,177–249 | Download=2 независимо от Email=1/Print=4; cached intersection/union не fresh authorization | Legacy current/all dictionaries | В A нет Download reader | Provider adapter существующего single-document scalar; текущий mask4 на стенде запрещает Download |
| DocumentDALC134,1487–1526 | Parameterized `dbo.fn_ПраваНаОтправкуДокументаИзАрхива(@КодДокумента)`; nullable Int | Legacy DALC | A reader отсутствует; batch1535–1597 не заменяет exact item | Future SQL provider, только исходный call; новые queries/functions/columns запрещены |
| DocumentReadSql9–33; SqlDocumentContentReader16–34,93–116 | Captured origin + full bounded catalog, TOP1025 | `IDocumentContentReader.ReadAsync(DocumentReadContext,int,CancellationToken)` | Не physical seal, не Download | Existing content reader; exact image extracted after full catalog validation, без сокращённого нового SELECT |
| DocumentEditingOwnerRegistry; Session169,194–201,399–404 | Archive key=origin+full image; private graph revision; owned artifact dictionary/queue | Existing archive editing owner/session | Client ContentVersion отсутствует; state read не reauthorization | Future extension existing owner, без второго registry или GUID из timestamps |
| AcquisitionEditingOwners / StandBoundary.FaxSources | Source GUID, actual sealed descriptor, independent current association | Actual fax stand owner | Native fax authority/Download reader absent | Existing stand authority only; native gate отдельно |
| LogDownloadDALC50–79; CreateDownloadControl488–523 | Single five-column audit before marked file; local bypass | Legacy audit/output owner | Native audit/preparation absent in A | Future audit/mark owner, no insert employee/time; snapshot trigger additionally enforces Download |
| CreateDownloadControl364–390,471–476 | Capture destination directory, trimmed+SQL-normalized reason, machine at Log446–450 | Legacy download form | Provider projector, bounded capture, reliable machine/current actor owner | Future composition; SQL reason calls сохраняются, WMI path mapping не authority для UNC |
| ImageToSendLogParameters70–89; ReadWriteDrawExtensions1465–1484,2220–2223 | Positive IDs, `00714D50-{log:X4}#D-{image:X4}-{employee:X4}`; PDF Keywords/TIFF first-directory description | Legacy marked writer | Current native output protocol не имеет archive mark field | Native fidelity gate; B13 seal/positive LogId не доказывают наличие метки |
| B13-FBR Borrow38 / Transfer46; B FinishedArtifact34–49 | Already-open immutable handle+length+hold transfers only on successful constructor | A existing provider + B existing consumer | Typed bridge отсутствует; B contract не импортирован | Future Infrastructure bridge, constructor failure retains A cleanup ownership |
| Pinned B Workflow38–71,116–176,225–240 | Exact guard, ordered receipts, local/archive admission separation, retained cleanup | B isolated workflow | No A current facts/audit and no startup activation | Shared DIV-134–136; staged coordinator integration only |

### Archive: exact item observation

| Fact | Exact owner/read | Freshness/invalidation | B mapping | Failure |
| --- | --- | --- | --- | --- |
| Origin/document/image selection | `DocumentViewLease.Key: DocumentSessionKey(Context,DocumentId)`; archive `DocumentEditingOwner.Key: DocumentEditingOwnerKey(Origin,Image)` | Capture original context and exact IDs; switching view cannot replace captured source | `ArchiveOutputSource(DocumentId,ImageId)`, stable ItemId owned by selection | Missing origin/image owner → G-ARCHIVE-HANDLE; no arbitrary ID lookup |
| Current origin visibility | Existing `SqlDocumentContentReader.ReadAsync(context,documentId,token)` → `DocumentContentSnapshot?`; `DocumentReadSql.For` includes Work/Catalog/Shared/Node/Search predicates | Re-read exact captured origin per guard; null/timeout means no usable observation | Available only after valid exact catalog row | Null/duplicate/inconsistent row → unavailable; read failure never stale cache |
| Full image metadata | `DocumentImageMetadata` all 14 constructor fields, plus snapshot main pointer/e-data; bounded `DocumentContentCatalog.Validate` | Compare whole actual record, not just ModifiedAt/ID; storage, format/pages/bytes and printed-form changes matter | Input to client version invalidation; real ImageId retained | Removed/mismatched image → changed/unavailable; metadata says nothing about pinned physical bytes |
| Source bytes/seal | Existing `ProcessEditingArtifactProvider` private lease; B13 finished `DocumentSaveArtifact` token/format/pages/bytes/SHA match | Reader hold and pinned read handle protect the prepared artifact; mutations denied while pin held | `IDiskOutputArtifactLease.Length`; availability requires real source lifetime too | G-ARCHIVE-HANDLE if only catalog/path exists; no path reopen fallback |
| ContentVersion | No existing output ContentVersion owner in A; metadata record revision is not GUID | Future existing selection/editor owner must mint once for actual inspection and invalidate on observed record/seal changes or owner close; not one new GUID per read | B `OutputItemFacts.ContentVersion` | G-CONTENT-VERSION; never hash dates into server concurrency token |
| Editing revision / exact options | Session `Capture()` returns `DocumentEditingViewSnapshot.Graph`; `graph.Revision` changes in single-consumer editing queue; `PrepareEditingOutput` invalidates on revision change | `ReadEditingState` returns before `sourceAuthority.RecheckAsync`; it proves queue-consistent graph, not current source/rights. Session-owned options and prepared output must match captured revision/pages/layers/format | `EditingRevision`, `SupportedTransports.Download` for this exact request | G-OPTIONS / revision mismatch → review/refusal; existing edit permission is not a Download gate |
| Current independent Download | Legacy single-document rights function; no A counterpart | Future scalar read for this exact archive ID after fresh source/graph observations; no current/all or batch Min/Max fallback | Download=`(mask & 2)!=0`; Email/Print independently mapped, unknown result refused | G-RIGHTS until implemented; NULL/undefined bits/refusal/timeouts do not permit output |

Minimal future release observation: keep captured identity/handle → existing full
origin catalog read → validate exact image/full record/actual source seal → obtain
existing owner's client version and queue-consistent graph/options → exact current
Download read → return exactly one corresponding B row or typed failure.
If source/graph changes during the observations, refuse/review rather than silently
retarget. Guard repeats after last destination-candidate I/O and on collision race.
The final gap between observation and commit remains: no DB lock, SQL transaction,
rowversion, CAS or permission receipt is promised.

`DocumentEditingAccessService.ReadAsync/RecheckAsync` checks full editing fields,
signatures, full image equality and a second property read. It is valuable for
editing preparation, but substituting it for Download can wrongly deny an allowed
read-only/signature-bearing export or wrongly authorize another transport. No
extra edit/property query is added just to implement a Download observation.
In particular, an existing editable prepared lease does not prove that every
Download-permitted signed/read-only source can be opened through that editor.
G-ARCHIVE-HANDLE must establish that separate source path without widening edit
permissions. B13-FBR accepts registered sealed PDF/TIFF artifacts only; it is not
a generic borrow of an arbitrary OriginalFile or local pathname.

### Local: four separate source variants

| Fact | Exact owner/read | Freshness/invalidation | B mapping | Failure |
| --- | --- | --- | --- | --- |
| FreeFile rights | Legacy SelectImagesControl.AddDroppedDocs216–228 grants All; AttachmentsCollectionControl.OpenFreeFiles394–405 and send-dialog free picker grant Email; NewWindowDocumentButton190/209 uses unsaved null call with comment about unknown provenance | **No universal rule follows from FreeFile alone.** Preserve actual entry route/right input, then review exact Download permission; no automatic widening from Email/unsaved to All | `LocalOutputSource(registration,FreeFile)` + independent rights captured from proven entry owner | G-FREE-RIGHTS; unknown entry path refused, not default All |
| FreeFile identity/version/lifetime | No current A generic registered local-file output owner found; legacy FileInfo/name/exclusive OpenOrCreate probe is not such an owner | Require registration with actual inspected immutable source and physical seal; filename equality/File.Exists cannot establish freshness | Available/client ContentVersion/OriginalFile support | G-FREE-OWNER; no synthetic Doc/Image IDs and no archive audit/mark |
| ImageFolder rights | MainForm7299–7305 → ResetFilesSendRights(true)82–88 → All | This exact route needs no rights SQL call. All is route policy, not proof of file availability | `LocalOutputSource(registration,ImageFolder)`, All rights only for proven folder route | Missing route registration → G-IMAGE-OWNER, no promotion of other sources |
| ImageFolder lifetime/version | No current A folder-source registration/seal owner found | Physical retained inspected source must outlive batch/cleanup; native viewer/archive reader is not a folder owner | OriginalFile or supported paged options; version invalidation by actual owner | G-IMAGE-OWNER / G-OPTIONS |
| ScanFolder rights | MainForm7295–7299 → ResetFilesSendRights(false) → GetSendRightForUnsavedDocument → nullable scalar | Re-read existing null function, independently Download bit; not ImageFolder All | `LocalOutputSource(registration,ScanFolder)`, exact current rights | G-SCAN-RIGHTS until adapter; current stand null-mask4 denies Download |
| ScanFolder lifetime/version | No A acquisition/registered ScanFolder output owner found | Must bind actual completed scan and immutable inspected source; fax owner cannot be reused with guessed type/IDs | Available/client version/graph revision where genuinely edited | G-SCAN-OWNER; SQL null result cannot prove file exists/sealed |
| FaxFolder rights | MainForm7289–7293 → ResetFilesSendRights(false) → same existing nullable scalar | Null call refreshed for exact fax provenance; current source association independent | `LocalOutputSource(registration,FaxFolder)` | G-FAX-RIGHTS; stand edit authority is not native Download permission |
| FaxFolder source identity/seal | `AcquiredFaxDocumentSaveSource(SourceId,Capture,Artifact)`; `StandDocumentSaveBoundary.RegisterFaxSourceAsync/ReadFaxSourceAsync/OpenAsync`; sealed descriptor matched to actual catalog/actor/origin/fax/defaults | Register verifies actual retained source before Sealed; Open requires current unassociated capture and returns owned lease. `RecheckEditingSourceAsync` checks current catalog/actor/association; it does not by itself rehash physical bytes | Existing acquisition `SourceId` can be mapped only by that real owner; client version needs owner extension, not CaptureId regenerated on each read | G-FAX-NATIVE / G-CONTENT-VERSION; stand evidence does not authorize production archive access |
| FaxFolder graph/options | `DocumentAcquisitionEditingOwner.Source/DraftId/ExecuteAsync/Subscribe`; same editing session queue; parent root owns combined close | Original source distinct from edited prepared output; current association change invalidates draft, no archive baseline invented | EditingRevision and actual supported selected page options | G-OPTIONS / stale revision → refusal |

For each local route the future finished lease is `BorrowLocal`, never
`BorrowArchive`; `ArchivePreparation=null` is enforced by B Workflow.CheckArtifact.
Rights SQL (if the route requires it) is a **read**, not local LogDownload audit.
Missing local owners remain four individually named gates; no universal success
fallback, second source store or fake archived identity is proposed.

### Audit, projections and archive mark admission

The observed legacy sequence is exact: StartDownload checks reason/attachments/path,
freezes UI, captures one path/reason and actual attachment order; per archive item
MakeDownloadTask calls LogDownloadedFile first, sets LogId/SendType.Disk, then
TryToDownloadFile builds mark and writes. Local branch bypasses LogDownloadedFile
and passes `useMark=false`. No compensation SQL exists in this path.

| Input/effect | Exact contract | Capture/proposed owner | Bounds/privacy/failure |
| --- | --- | --- | --- |
| Document/image | Actual positive archive IDs, single `Log(int,int,string,string,string)` overload; positive returned identity required | Future exact archive preparation owner from captured source, not UI text | Null/zero/negative/mismatched identity blocks bytes. Legacy checks `<0`, while BuildMark requires `>0`: zero false-admission bug is not preserved |
| Путь | **Destination directory**, not logical filename/full target name: GetPathToDownload trims UI string and converts mapped drive prefix to ProviderName via WMI, longest matching prefix | Future trusted destination registration captures proven physical directory + original audit projection once before batch; collisions do not change audit directory | Offline snapshot nvarchar500; no silent truncation. Native B supports fixed unsynced local destination only; a mapped/UNC audit projection is not proof of supported transport |
| ПричинаСохранения | Raw reason retained in plan; validate trimmed length>=2. Audit projection invokes existing `Инвентаризация.dbo.fn_SplitWords(Инвентаризация.dbo.fn_ReplaceKeySymbols(@text))` on trimmed reason | Future provider projector before per-item audit; same captured value for batch. Legacy failure returns trimmed input after logging; reproduce/document typed failure path, not silently substitute client normalization | Offline snapshot nvarchar300 after projection; refuse overflow, no repair/truncation. Native normalization owner absent → G-REASON. No raw reason in telemetry |
| СетевоеИмяКомпьютера | LogDownloadedFile uses `Environment.MachineName` | Runtime preparation owner, not editable UI field | Legacy binds NVarChar, snapshot stores varchar50 Cyrillic_General_CI_AS: encoding/length must be proven, not inferred Unicode acceptance; G-AUDIT-PROJECTION |
| КодСотрудника / ВремяСохранения | Not in client INSERT. Offline trigger derives employee from `SUSER_SID`, checks Download bit2, rewrites doc/employee/UTCtime; exactly one inserted row allowed | Server owns both; no caller field/extra UPDATE | Existing single autocommit statement, five targets, no batch audit/CAS/outer SQL+FS transaction |
| Employee in mark | `DocumentEnvironment.CurEmp.ID>0`; mark has image/log/employee hexadecimal minimum-width X4 and `#D` | Existing archive workspace employee observations (`ArchiveSql.Employees`) identify actual actor; future preparation must resolve exact current actor, not owner of substituted folder. No new employee SQL workflow approved here | G-MARK-ACTOR if identity cannot be tied to current runtime source. Mark employee is bytes metadata, never extra audit client write; no raw mark in logs |
| Marked bytes | PDF appends mark to existing Keywords only when metadata not encrypted; TIFF writes description in first emitted directory; page/options/annotations fidelity remains mandatory | Future isolated mark preparation owner over existing output pipeline, before borrow | `NativeOutputPlan/Begin` currently expose no mark field. G-MARK-FIDELITY: no unmarked fallback or synthetic positive admission |

Length facts come only from the previously exported schema snapshot, not a runtime
schema scan. They do not authorize modifying table/columns or normalizing inputs
silently. The snapshot's server trigger establishes ownership, not its presence/
deployment at production. Read-only stand probe does not exercise that trigger.

Future `DiskArchivePreparation(DocumentId,ImageId,LogDownloadId)` is created only
after actual five-target audit succeeds with positive identity and exact marked
bytes have been inspected/sealed for the captured options. Audit success followed
by writer failure, revoke, cancellation or publication failure leaves the row.
Unknown audit execution must block automatic replay; no identity may be guessed.
Unknown publication retains separate process-local reconciliation/cleanup evidence,
not another audit/mark preparation. SQL error sanitization owns private DB details.

### Proposed runtime ownership graph — not wiring

1. Existing selection/view owner holds captured origin+IDs or exact local
   registration/acquisition. Existing editing/acquisition session retains source
   leases and graph. Future selection scope belongs to this existing lifetime;
   client version/ItemId are scoped observations, not a new global registry.
2. Future A facts adapter composes existing reader/owner and exact rights provider,
   with finite cancellation and one-row mapping. Its inputs include the immutable
   plan item, captured owner handle, original origin, exact support and current actor.
   No unrelated workspace snapshot or caller-supplied facts may masquerade as fresh.
3. Archive-only A preparation owner projects reason/path/machine, calls actual
   legacy-pattern audit once, prepares/inspects marked bytes using existing isolated
   worker and exact graph revision. Local owner takes its actual finished source
   without audit/mark; source original is neither associated nor deleted.
4. Existing A provider `BorrowFinishedSaveArtifactAsync` lends handle+length+hold.
   Future Infrastructure source adapter calls existing `Transfer` with B
   `FinishedDiskOutputArtifact.BorrowArchive` or `.BorrowLocal`. Constructor failure
   transfers nothing and A Dispose owns both cleanup steps. Success transfers them
   exactly once; A wrapper Dispose is then NOOP, not another stream owner.
5. Future A desktop/runtime output scope owns one B `DiskOutputWorkflow`, one
   publisher, trusted destination registration and current-facts/source adapters.
   UI owns only awaited commands/view state. No new instance to escape quarantine.
6. Workflow releases destination first, artifact second even if first failed;
   B artifact attempts stream close and hold release independently. A reservation
   retires only when physical handle closed **and** hold released. Root provider
   close must await consumer hold, not dispose borrowed source prematurely.
7. Unknown retains publisher reservation/identity+digest. Same publisher explicit
   `ReconcileAsync(operationId,itemId,token)` observes actual effect; it never replays
   publish/audit or removes target by matching name/size. Once known, workflow
   `RecoverCleanupAsync()` retries retained cleanup only. Preserve original Unknown
   receipt separately from reconciliation observation.
8. Close fences admission, cancels/drains actual owned tasks, retains
   ClosedQuarantined references on failure. Destination registration stops new
   reservations while preserving current evidence; publisher/registration disposal
   occurs after workflow drain/recovery. Source selection/editor can retire only
   after its remaining leases/holds are proven released. No unbounded retry timer.

B default batch timeout2min / cleanup15s are cooperative adapter requirements,
not forced termination of kernel work. Registration close<=30s does not certify
that a still-running native job stopped. Process-local output recovery must not be
confused with B13 standalone durable save journal or fresh-process production recovery.

## Named gates and acceptance evidence

| Gate | Responsible future owner | Evidence required before release |
| --- | --- | --- |
| G-B-CONTRACT | Coordinator | Make accepted B contracts available read-only in approved integration checkout; A does not import B or duplicate contracts |
| G-ARCHIVE-HANDLE | A existing view/editor/provider composition | Exact origin/image membership, actual source pin, revoke/change/close tests; do not reopen arbitrary path |
| G-CONTENT-VERSION | A existing selection/editor/acquisition owner | Stable version across identical re-read; new version/refusal on metadata/seal change, disappearance/owner close; no date-based DB token |
| G-RIGHTS | A SQL provider | Existing single scalar, nullable Int route, independent bit2, denial/null/timeout/revocation; current mask4 proof is negative only |
| G-FREE-RIGHTS / G-FREE-OWNER | A actual free-file entry/registration owner | Preserve route-specific rights, register/pin/inspect source, caller closure/mutation; no blanket FreeFile permission |
| G-IMAGE-OWNER | A actual image-folder owner | Proven disk-folder provenance, current source seal/lifetime/version; All route does not imply availability |
| G-SCAN-OWNER / G-SCAN-RIGHTS | A actual completed scan owner + provider | Registered acquisition, association/version/close and null-call Download checks; no fax substitution |
| G-FAX-NATIVE / G-FAX-RIGHTS | A native fax acquisition owner + provider | Existing fax stand authority is only simulator evidence; native source completion/association/seal/current unsaved permission required |
| G-REASON / G-AUDIT-PROJECTION | A provider/trusted registration preparation | Existing SQL normalization, post-projection bounds, directory/mapped-path/machine encoding; no raw logs or silently truncated inputs |
| G-AUDIT | A existing-pattern audit owner | Five targets, positive identity, server-owned actor/time, failure-before-output, success+filefail leaves row, Unknown no automatic reinsert |
| G-MARK-ACTOR / G-MARK-FIDELITY | A current actor composition / existing isolated worker | Exact #D format/minimum-width hex/current actor and real PDF/TIFF extraction; existing metadata preservation, page/options/layer fidelity; encrypted metadata case requires explicit unsupported/refusal contract |
| G-OPTIONS | A existing renderer/preparer | Support for exact format/pages/annotations/stamps/colors; never infer capability from general Download support |
| G-ACTIVATION / G-GUI | Coordinator then A startup/view owner and B output owner | Reviewed composition/DIV, explicit activation whitelist, finite legacy-layout GUI including unexpected open state; no empty success |
| G-2008 / G-PRODUCTION | Native provider/deployment owner | Real SQL2008R2 execution + actual archive paths/permissions/defaults/trigger/mark; SQL2022 Developer probe is not compatibility proof |
| G-DESTINATION / G-RECOVERY | B platform owner + coordinator | UNC/cloud/removable/long paths/hostile ancestors/fresh-process crash recovery all remain unsupported separately; local fixed NTFS evidence only |

## Two sequential future task proposals — coordinator approval required

### Proposed A prerequisite: facts/audit/bridge composition

First make G-B-CONTRACT available by coordinator integration; **executor cannot
fetch/import B or add temporary project references/copies to compile**. Source-backed
contracts above constrain every implementation. This proposal is not permission
to start; exact supporting owner-extension design must be approved at assignment.

Proposed A-only file whitelist (existing paths verified; new paths explicitly new):

- `src/DocView.Persistence.SqlServer/DocumentRelease/SqlDownloadRightsReader.cs` (new).
- `src/DocView.Persistence.SqlServer/DocumentRelease/SqlDownloadAuditWriter.cs` (new).
- `src/DocView.Persistence.SqlServer/DocumentRelease/SqlDownloadReasonProjector.cs` (new).
- `src/DocView.Infrastructure/DocumentRelease/DiskOutputFactsAdapter.cs` (new, implements B existing port).
- `src/DocView.Infrastructure/DocumentRelease/DiskOutputArtifactSourceAdapter.cs` (new, implements B existing port).
- `src/DocView.Infrastructure/DocumentRelease/DiskOutputPreparationOwner.cs` (new, composition, not store/registry).
- `src/DocView.Infrastructure/DocumentRelease/DiskOutputLifetimeOwner.cs` (new, preserves actual B owner references).
- `src/DocView.Application/DocumentEditingSession/DocumentEditingOwnerRegistry.cs` and new `DocumentEditingOwnerRegistry.Release.cs` only if coordinator approves extending existing capture/version owner; no second registry.
- `src/DocView.Application/DocumentEditingSession/DocumentAcquisitionEditingOwners.cs` only for the same existing-source capture/version ownership; stand facts cannot become native authority.
- `src/DocView.Presentation.Wpf/DocumentEditor/DocumentEditingRuntime.cs` plus new `DocumentEditingRuntime.Release.cs`: dormant ownership composition/close ordering only, **no startup command activation**.
- `tests/DocView.Tests/DocumentReleaseFactsTests.cs`, `DocumentReleaseAuditTests.cs`, `DocumentReleaseBridgeTests.cs`, `DocumentReleaseLifetimeTests.cs` (new; outside B roots).
- `docs/features/agent-a-b14-release-prerequisite-assignment.md`, `agent-a-b14-release-prerequisite-validation.md`, `docs/audits/agent-a-b14-release-prerequisite-handoff.md` (new).

This narrow prerequisite can implement exact rights/audit projection/admission,
owner observation/borrow plumbing and **typed refusal** where no native marked
source exists. It cannot honestly activate archive output yet: real #D bytes require
an additional explicitly assigned mark/fidelity implementation in existing
`NativeOutputPlan.cs`, `NativeOutputProtocol.cs`, `NativeOutputHost.cs`,
`PdfDocumentOutputWriter.cs`, `TiffDocumentOutputWriter.cs` and provider output
preparation. These files are **not** silently added to this proposed narrow whitelist.
Likewise FreeFile/ImageFolder/ScanFolder native owners are missing, so no successful
fallback is allowed. Coordinator may expand/separate that work before assigning A;
the exact blockers must be resolved rather than treating acceptance of this report
as release readiness. Future tests follow logic → applicable visual → tests/GUI;
absence of new UI is documented, not synthetic GUI success.

### Proposed B activation: accepted owners only, after A prerequisite acceptance

Starts only on coordinator's explicit task after required gates for the **selected
source subset** are actually closed, shared DIV merged and A bridge/runtime
available. Conditional task cannot declare general production B14 complete.

Proposed B-only whitelist is exactly its seven owned roots:

- `src/DocView.Domain/DocumentOutput/`.
- `src/DocView.Application/DocumentOutput/`.
- `src/DocView.Infrastructure/DocumentOutput/`.
- `tests/DocView.Tests/DocumentOutput/`.
- `docs/features/document-output-planning/`.
- `docs/features/document-output-disk/`.
- `docs/features/document-output-filesystem/`.

B implements only consumer integration/lifetime/receipt behavior in those roots,
using accepted A facts/artifact preparation; no SQL/provider/editor/UI edits and
no copying A internals. Prove current guard at each candidate/commit race, actual
borrow transfer/close, admission mismatch/local-no-audit, ordered partial/Unknown,
cancel-after-confirmed, quarantine/reconcile/drain, reserved-name/collision refusal.
Run B existing regression plus real supported local NTFS transport; native
rights/audit/mark evidence must be supplied by A, not B synthetic fixture.
Startup/UI enablement is **outside these seven roots** and needs a later explicit
A/coordinator integration whitelist after B acceptance. The two agents have zero
simultaneous writers; coordinator alone merges/activates. Unsupported source or
destination remains a named refusal even after supported subset integration.

The executable plan is thus conditional and bounded: verified adapters can be
assigned now, absent production owners cannot be fabricated. No production code,
B contract import, native audit write, startup or output activation performed here.
