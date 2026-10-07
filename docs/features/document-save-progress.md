# B13 — текущая реализация и оставшиеся задачи

## A-DEV-04: connected target/edit/save/delete — executor candidate

[Assignment](agent-a-image-workflow-assignment.md) recorded before implementation,
coordinator base0cab81e. Bounded metadata target browser, shared live SaveAll,
supported stand same-image replacement, exact image-deletion/recovery desktop and
cross-operation C1 admission are composed in the standalone root. Preparation
shutdown handoff now also verifies full stand editing captures before releasing
temporary output to the existing durable stage; source dirty state is not reset.
Candidate `785f8e8ead675c4ea405fda384270decb21c50a2`; Release build passes,
0warnings/errors. 28 new regression instances include actual-worker save/recovery
and metadata deletion. Four connected local/UNC/lost-save/lost-delete GUI cases
passed with actual normal root/observed decoder exits and retained source/canonical
hashes. The final full unfiltered SQL/save result is 2169/2169 PASS, native exit0, zero failures/skips, 748.9s.
An actual new-window idle-close reentrancy bug was fixed; one cold worker startup
timeout remains unexplained, not claimed resolved by later successful starts.
All49 B-reserved views/frozen support and native/browser/B14/DataAccess gates remain
unchanged. [Handoff](../audits/agent-a-image-workflow-handoff.md) names checked
source/results and remaining capabilities. B13.01/B13.02 stay InProgress;
native master/full-original/file CAS, native merge/document/form deletion,
production follow-ups, fresh-process recovery without originating trusted handle,
SQL2008R2 runtime, large-save profiling and production parity remain open.

## A-DEV-02: existing rendition / printed replacement desktop, 06.10.2026

Reviewed C1 correction was accepted by the coordinator in
[review](../audits/agent-a-recovery-retention-review-2026-10-06.md).
The next [desktop assignment](agent-a-existing-rendition-desktop-assignment.md)
is implemented at `940fe52f86d5b46705ae0e27c63beba326122d34`:
local import into the actual complete receipt's document, first printed form,
all-matching replacement, fresh explicit review and separate affected draft
disposition, both MakeMain branches, exact unknown/reopen/completion retention.
Existing C1 execution gate now also covers rendition/printed commands; no new
save engine, journal, provider or native server access patterns.

[Validation](agent-a-existing-rendition-desktop-validation.md) and
[handoff](../audits/agent-a-existing-rendition-desktop-handoff.md) contain current
counts/source and limitations. Final local/UNC GUI matrix is 14/14 with actual
normal exits and retained source/canonical history; 27 new regression cases
include real-worker paths. Full SQL/save opt-in suite passed 2135/2135, normal
exit 0, zero failures/skips; discovery/TRX reconciled 2109+26=2135. Shared stand
released at 2026-10-06 17:48:11 UTC. This is executor evidence for coordinator review,
not whole B13 or production acceptance. Forms remain A-owned candidates.

Historical A-DEV-02 remaining list is superseded by A-DEV-04 only for the supported
stand target browser, full editing capture/replacement and image metadata deletion.
Native full-original/master RPC, native merge/document/form deletion/follow-ups,
large-save profiling, SQL2008R2 runtime and production parity remain open.
Multiple old matching printed images are covered by pure group/proof guards,
not a manufactured actual-worker legacy duplicate fixture. B13.01/B13.02 stay
InProgress; no B14/browser or B whitelist expansion. Historical composition gaps
below are superseded only for the explicitly connected current stand routes.

## A-DEV-01: subset/remainder/copy desktop, 06.10.2026

ADEV-R1 correction/review takes priority over further stages. The previous 14-case
GUI and full test results below did not cover P→Q displacement; coordinator review
returned CHANGES_REQUESTED. Current source and interleaved evidence are in the
[retention correction handoff](../audits/agent-a-subset-recovery-retention-handoff.md).
B13 remains InProgress and new forms remain A-owned pending coordinator review.

C1 executor verification at `fc220bd`: 67/67 targeted, complete 16/16 local/UNC
matrix and 2108/2108 full SQL/save tests; no failures/skips, normal exits and
released stand. New writes cannot displace an unresolved ordinary/fax/subset
result; exact completion plus explicit remainder disposition restores admission.
This is submitted correction evidence, not coordinator acceptance.

[Assignment](agent-a-b13-subset-desktop-assignment.md),
[validation](agent-a-b13-subset-desktop-validation.md) and
[handoff](../audits/agent-a-main-development-handoff.md) supersede the historical
subset/remainder/copy composition gap below. A complete actual stand receipt opens
its shared multi-page editor; a proper captured subset uses the existing save
engine and independently owned remainder. Fresh original replacement review,
explicit discard and separately leased lazy readonly copy are wired to actual
windows. First/second unknown retain exact originating IDs, readonly reopen and
existing explicit missing-group completion; image content is never resubmitted.
Stand shutdown verifies a durable independent stage before volatile preparation
handoff, with negative ownership and real-worker recovery regressions.

Twenty-seven focused tests pass; final supervised local/UNC matrix passes 14/14
with actual worker/source/exit checks. Full unfiltered evidence is recorded in
the linked validation after execution. New forms are candidates for coordinator
review, not added to B's whitelist. B13.01 and B13.02 remain **InProgress**:
existing rendition/printed/deletion desktop completion, native full-original RPC,
master merge/delete, native follow-ups, large-save performance, SQL2008R2 runtime
and production parity are still open. No B14 or browser activation.

## B13-RD: exact-result recovery desktop, 06.10.2026

[Concrete assignment](agent-a-b13-recovery-desktop-assignment.md) and
[validation](agent-a-b13-recovery-desktop-validation.md) add actual modeless
recovery and fresh explicit completion confirmation to the standalone root.
The root retains an actual partial/Unknown result and opens checking for that
operation; it never selects a replacement source or dispatches content again.
Readonly checking, same-scope runtime reopen and explicit completion are separate
commands. New confirmation uses current review/AttemptId; cancelled/closed prompts
do not approve. The existing stand provider applies only missing groups.

`--demo-save-recovery` installs the existing one-response-loss simulator seam in
a captured private scope; `--demo-save-unc` additionally selects the marked UNC
archive. Ordinary/native startup does not receive the fault. Reopening runtime in
the same process retains the originating handle and catalog/journal/artifacts;
no generic journal scan or second handle store is introduced. A fresh process
without a trusted originating handle has no recovery entry.

This slice composes reviewed completion under existing DIV-132. It does not
complete all B13 desktop routes: existing/printed/deletion
composition, native save/replacement/merge/contracts, optional native follow-ups,
large-save profiling, SQL2008R2 runtime and production parity remain open.
Both B13 registry rows remain InProgress. Historical evidence below remains
dated; its former reviewed-completion composition gate is superseded here.

## Agent A: current supported-scope acceptance, 05.10.2026

This audit branch stops after its handoff; it does not advance to B14. The older
compiled-only paragraphs below are historical evidence, superseded for the tested
capabilities by [current validation](agent-a-b13-validation.md).

Two confirmed runtime defects were fixed: namespace-wide remainder restoration
and shutdown transfer used an empty operation ID that the per-operation admission
guard rejected. Only those two lifecycle paths admit namespace observation;
save/mutation IDs remain mandatory. Realized person items now expose the displayed
caption to accessibility/UI Automation through a WPF container binding.

Current GUI: `tools/Test-DocViewSave.ps1` completed local and actual UNC
new-document save, explicit warning/requisites transition, cancelled native picker,
source hash preservation and actual process exit. `-Fax` completed acquired-source
editing, dirty root close/Cancel, usable retained editor, explicit Discard and actual
child/root exit. Independent supervisor owns finite scenario/step deadlines;
screenshots/results are in TEMP, not Git. Initial failed runs exposed the lifecycle
defects; they are not counted as acceptance. No native archive parity is claimed.

Actual-worker tests: `DocumentSaveStandRuntimeTests` exercises edited fax SaveAll
with exact association and refused implicit dirty shutdown; SavePart with an
independent remainder/copy/discard; printed-form replacement; restart observation;
and lost published response followed by explicit reviewed completion without a
second file publication. `DocumentSaveDispatchBoundaryTests` covers lost/cancelled
responses, duplicate submit, pre-dispatch rejection and no replay after restart.
`DocumentSaveOwnershipTests` covers lifecycle restoration/transfer, cancellation
join and refused/retryable close. Simulator receipts cannot checkpoint native edits.

Desktop entry remains deliberately restricted to the composed new-document and
acquired-fax routes, plus exact-result recovery and reviewed completion added by
B13-RD above. Existing-rendition/printed/SavePart/remainder/copy/deletion windows
have portable/Application implementations but are not
all composed into this root and have no current GUI acceptance. They must not be
labelled StandVerified as complete end-to-end scenarios. Integrator must compose
each assigned view/ownership route and run finite GUI before advancing those statuses.
Native CopyImage/merge/document/form delete and native source/file replacement
remain disabled until exact master/file/conditional-effect contracts are available.
Work/message/navigation/forms remain unavailable in simulator composition rather
than sending private stand IDs to native B04/B06/B11 ports. Production URL/hardware,
SQL2008R2 runtime comparison and whole-stage production parity remain outstanding.

## Исторический остаток B13 (05.10.2026)

Этот список сохранён как история прежнего среза. Актуальные поддерживаемые
stand-маршруты и оставшиеся gates перечислены в A-DEV-04 выше; прежние pending
и переход к B14 ниже не являются текущим заданием или разрешением координатора.

Этап всё ещё InProgress, фаза логики. Исторические срезы ниже не заменяют этот
список и не означают functional/production parity.

- Довести оставшуюся доступную логику маршрутов; никакого повторного файлового
  dispatch при неизвестном исходе. Изменённый факс имеет общий acquisition-owner
  и typed SaveAll transfer; отдельная stand desktop composition подключена,
  но новые runtime/GUI проверки ещё не выполнены.
  Native acquisition/file discovery остаётся отдельной capability.
- Довести окна/команды SaveAll, SavePart, ChangeFile, CopyImage,
  AddDB/Similar, выбор судьбы остатка, отдельную копию и recovery. Первое окно
  AddDB для нового документа/изменённого факса на стенде подключено. Затем привести
  композицию к legacy; portable ViewModels ещё не означают desktop integration.
- Подключить root continuation для Work/message/navigation/forms к фактическому
  завершению и владению окнами, не к предполагаемым положительным IDs.
- Завершить доступную часть B13.02; native merge/document delete и полноценный
  native file CAS остаются unavailable до оригинальных server/file contracts.
  `master.dbo.sp_Delete_Документ` отсутствует в исходном снимке; его не вызываем
  на пробу и не подменяем новым DB workflow. Production contact URL также отложен.
- После всей доступной логики/визуала: новые unit/application/contract/simulator/
  SQL/fault/crash tests и конечные supervised GUI. Проверить actual UNC, большие
  TIFF/PDF, отзывчивость, cancellation/close/restart и устойчивую partial recovery.
- Отладить найденное, обновить evidence/limitations реестра и перейти к B14.
  Закрытие доступной stand capability не должно заявлять неподтверждённую parity.

Acquisition editor foundation05.10.2026: existing private page engine now uses a
source-bound authority strategy. Archived sessions retain original access/signature/
revision checks; acquisitions carry actual registered fax source and have no archived
baseline or synthetic DocId/ImageId. Dedicated factory performs authority/open/exact
inspection/authority/ownership transfer, with full-page cache off. Stand recheck is
metadata-only and sees current association. Runtime now composes a separate bounded
shared source-GUID registry with actual borrowed draft handles and conditional close.
Parent close admission covers both groups; acquisition dirty/unknown refusal does not
dispose the parent or child's queue. Exact draft/revision SaveAll transfer now uses
the original shared page consumer and registers new output ownership before
validation. Portable creation dialog accepts the edited capture, preserves original
fax defaults/date/association, and cannot substitute picker input. A lock-free bounded
occupied-source hint denies unmodified save while a draft opens/is owned; actual
reserved source operation denies further acquisition authority. No boundary gate
awaits the child queue. Subsets/fragments/remainders stay unavailable for this route.
Remaining desktop routes and new functional acceptance remain pending; this is
not production fax-save parity. [Assignment](document-save-acquisition-editing-assignment.md), DIV-133.
Common editor composition now uses IDocumentEditingDraftOwner commands/subscriptions
for both source types. The same portable host queue owns separate typed identity
maps, acquisition view admission and last-view/collect-all shutdown decisions;
no acquisition can sign or enter archive-only navigation/capture. A metadata-only
CaptureAcquisitionSave creates the exact SaveAll intent from current publication.
The common-view slice alone did not wire a desktop entry; the subsequent slice below does.
Standalone desktop entry slice05.10.2026: --demo-save/--demo-save-unc return before
native DB composition and use distinct pinned TEMP protocol scopes, with the existing
marked local/share archive. Portable DocumentSaveStandViewModel owns commands/status/
finite cancellation/conditional close; WPF adapter owns runtime/shared acquisition
editor and each modeless save review. Initial source-shaped AddDB window preserves
narrow requisites → expanded Description/Image/Links/choices layout and two-step OK.
Original no-number/name/date/person input stays raw; separate second-page description
update preserves reviewed requisites and is revalidated before dispatch. Virtualized
bounded fixture lists grant no authority. Picker/typed warning windows observe actual
close and supply finite cancellation; no native Work/message/form fallback or cache
enablement. Required stand completion never clears the acquisition draft. These are
compiled capabilities, not runtime/GUI acceptance. Remaining existing/subset/remainder/
copy/recovery/delete windows and actual root native continuation remain pending.
Common-view validation: focused format/verify passed; full Release0warnings/errors
3.79s;59existing architecture/MVVM/editor-state/session/host regressions
PASS/0SKIP/0FAIL2s; plan consistency passed. New acquisition view/save/GUI acceptance
has not run. Native owner/signature/server contracts remain unchanged.
Validation: focused format/verify passed; full Release0warnings/errors4.75s;
50existing architecture/MVVM/editor-state/session regressions PASS/0SKIP/0FAIL1s;
plan consistency and133 DIV fingerprints passed. New acquisition editing/save/
worker/GUI acceptance has not run; native file capability remains unavailable.
Shared registry validation: focused format/verify passed; full Release0warnings/
errors3.92s;59existing architecture/MVVM/editor-state/session/host regressions
PASS/0SKIP/0FAIL1s. This does not establish acquisition registry/worker/GUI acceptance.
Edited transfer validation: full Release0warnings/errors6.89s;59existing
architecture/MVVM/editor-state/session/host regressions PASS/0SKIP/0FAIL1s;
plan consistency passed. New edited-fax functional/worker/GUI acceptance is pending.

Trusted stand fax fixture composition05.10.2026: runtime now owns a bounded async
provisioning queue using actual inspected provider leases and original source
intent/seal operations. Repeats verify durable source without reopening input;
pending unsealed evidence refuses another copy. Source/working cleanup are separate;
root dirty-close refusal retains the service, accepted shutdown drains it before
provider teardown. [Assignment](document-save-fax-fixtures-assignment.md).
Only synthetic stand capability; no native acquisition/save authority or new stage
functional/crash/UNC/GUI acceptance claimed.
Validation: focused format/verify passed; full Release0warnings/errors4.40s;
35existing architecture/MVVM/editor-state regressions PASS/0SKIP/0FAIL1s and plan
consistency passed. Fixture/worker/lost-response/restart runtime acceptance pending.

Explicit partial-completion logic05.10.2026: optional standalone port and portable
MVVM review current exact content, original person/link/fax identities and refreshed
targets. Fresh approval is durably fenced before missing groups, with immutable
bounded history; confirmed groups and file dispatch are never repeated. Coordinator
serializes explicit actions and journals observed masks before read-only recovery;
late cancellation does not erase actual progress. Native finalizer does not implement
this optional workflow; see [assignment](document-save-completion-continuation-assignment.md)
and DIV-132. Concrete recovery window and whole-stage acceptance remain pending.
Validation: focused format/verify passed; full Release0warnings/errors9.82s;
35existing architecture/MVVM/editor-state regressions PASS/0SKIP/0FAIL1s;
plan consistency passed and132 DIV fingerprints matched. No new partial-completion,
fault/crash/SQL/UNC/GUI acceptance has run.

Printed-form replacement logic05.10.2026: stand captures all existing same-form
renditions and their actual completed owners, reserves affected owner-free editors
as one group, checks publication capacity before file dispatch, and publishes new
content/removal/main plus immutable history in one private catalog CAS. Old files
and operation proofs remain retained. Native full-insert RPC and its server-owned
deletions are unchanged; see [assignment](document-save-printed-replacement-assignment.md)
and DIV-131. Focused format/verify passed; full Release0warnings/errors11.12s;
plan consistency passed and131 DIV fingerprints matched. New functional/crash/UNC/
GUI acceptance remains pending; this does not establish native atomicity or parity.

Registered unmodified fax-source slice05.10.2026: intent-before-copy, independent
seal acknowledgment, fresh owned preparation lease, source-bound admission and
ordered persons/links/fax proof compile. Portable acquisition review preserves
template/user requisites and carries exact source/fax identity. Native two-column
association SQL is unchanged; private fixture persistence is not production DB
authority. Focused format/verify passed; full Release0warnings/errors5.90s;
35existing architecture/MVVM/editor-state regressions PASS/0SKIP/0FAIL1s; plan
consistency passed. New fax/worker/crash/UNC/GUI acceptance has not run.

## История реализации и проверок

Registered stand fax-facts slice05.10.2026: private optional version1 acquisition
collection has immutable history/128-record budget, trusted namespace/actor/person
registration and separate current association reads. Runtime capture is composed;
no fax file permission, dispatch or association write is enabled. Focused format/
verify passed; full Release0warnings/errors3.17s;35existing architecture/MVVM/editor
state regressions PASS/0SKIP/0FAIL1s. This is not new fax/worker/crash/GUI acceptance;
the source owner and common review integration remain outstanding.

Fax read-only acquisition slice05.10.2026: detailed legacy source assignment,
neutral timed/cancellable capture, separate native acquisition context and original
SQL fax/contact/folder reader compile. Current association and absent transfer time
stop before preparation. No file source, association/status/audit write or native
save composition is enabled. Focused format/verify passed; full Release0warnings/
errors2.63s;35existing architecture/MVVM/editor-state regressions PASS/0SKIP/0FAIL1s;
plan consistency passed. No new B13 functional/SQL/GUI acceptance claimed.
Registered stand acquisition and actual file-owner wiring continue under the
[fax assignment](document-save-fax-assignment.md).

Latest logic slice05.10.2026: standalone page remainders now have optional durable
private companion mapping and explicit cleanup history, acknowledged before first
dispatch, with the second identity pinned before submit. Startup restores readonly
metadata only; a renewed temporary lease is opened lazily for actual copy/replacement.
Root close transfers only independently verified companions; unknown first/second
outcomes are retained without replay. Source and canonical files/SQL contracts remain
unchanged. See [subset assignment](document-save-subset-assignment.md).
Native/local restart, concrete desktop windows and new whole-stage crash/UNC/GUI
acceptance remain pending; compilation/existing regressions are distinct evidence.

Validation of durable companion wiring: focused dotnet format/verify passed;
final full Release0warnings/errors4.75s. Existing architecture/MVVM/editor-state
regressions35PASS/0SKIP/0FAIL1s. Migration-plan consistency passed and130 DIV
fingerprints matched. No new B13 retention/pin/crash/UNC/GUI tests have run.

Second pre-admission rejection follow-up now preserves the actual closed coordinator
response with private operation-absence evidence and a same-catalog no-replay fence.
Missing journal is still unknown. Restart restores that actual response for explicit
discard/copy; another source save under that identity remains forbidden. Failed
observation publication retains the response but does not unlock cleanup; explicit
recovery/close retries observation storage only. Whole-stage runtime tests pending.

Validation of rejection persistence: focused format/verify passed; final full
Release0warnings/errors4.43s. Existing architecture/MVVM/editor-state regressions
35PASS/0SKIP/0FAIL1s; these do not establish new rejection/crash/GUI behavior.

Срез 05.10.2026. B12 завершил supported-capability stand acceptance;
B13 находится в фазе **логики**, до visual и нового stage test/GUI corpus.
Работать только по [save assignment](document-save-assignment.md) и
[прочитанным source routes/triggers](document-save-routes-analysis.md).

| Часть | Реализовано | Оставшееся / границы |
| --- | --- | --- |
| Neutral контракты | Mode/target/property/person draft, full source/destination/link baselines, captured subset/fragment/output, inspected artifact, actual IDs, printed/original/main receipt facts, phase/required/optional result | Подключение конкретных подготовки/preflight/finalization adapters |
| Preparation | DocumentSavePreparation: one-shot local picker либо exact shared editing draft → captured native page graph/crop/options → existing TIF/PDF writer and independent geometry evidence;16 retained operations, alias-safe lease ownership/observed cleanup; closed Application issue types не меняют SQL errors | Temporary/durable lifetime подключает stand staging; desktop Save не подключён. Новые adapters пока не прошли функциональную приёмку |
| Shared editing source | DraftId + exact origin/full baseline/revision, registry preparation reservation, internal typed queue request, independent output ownership before validation, original annotations/selected page order preserved | Нет checkpoint/reset dirty. Race/cancellation/shutdown acceptance tests входят в общую test phase B13 |
| Save queue | Один consumer,16 waiting, bounded duplicate cache, deadline включая очередь, current recheck, durable intent до единственного dispatch | Stage fault/race/cancellation acceptance после всей логики и visual |
| Partial finalization | Original ordered persons batch, general-link RPC and two-column fax association; bounded current full revisions/independent post-read. Reduced replacement and empty full-insert selection perform no person DML; verified unchanged metadata completes that group. Unknown native CopyImage is gated. Earlier verified groups/IDs survive partial failures and recovery never loses bits or resends | Native composition/SQL/fault tests pending; file capability unavailable. [Source assignment](document-save-finalization-assignment.md) |
| Receipt/recovery | Exact IDs/archive/format/pages/bytes/hash, canonical image/actor/printed/original/main and properties, actual required-step mask; probe без resend, typed safe logging. Failure с наблюдёнными положительными output IDs сохраняет их без автоматических probe/finalization/cleanup | Explicit required-finalization review after lost response; startup/event wiring; unknown new IDs требуют operator reconciliation |
| Private journal | Business-neutral worker command,10s deadline/finite teardown; owned local/TEMP root, ACL/marker, exclusive lock,8KiB record,256 active, whole-record CAS, terminal relocation recovery | Process crash/power-loss/lock/corrupt-record integration corpus ещё не выполнен; не подключён к production Save |
| Durable private artifacts | Separate worker copy/read/delete, exact provider reader reservation, pooled128KiB/hash/fsync, durable Copying/FileCreated/Sealed,4GiB/256-operation limits; private copy переживает temporary provider disposal | Compilation прошла. Stand staging использует retained copy; real copy/crash/ACL/retention acceptance — в общей B13 test phase |
| Stand staging | StandDocumentSaveStaging → separate filesystem worker, fixed ArchiveId/marked root, private root-bound ownership ledger, ~GUID.PDF/TIF Temp, pooled streaming/independent hash, source held under cross-process lock, no partial copy replay | Нет SQL/native save/dirty checkpoint. Server catalog/dispatch и desktop ещё pending; UNC/crash/runtime acceptance после всей logic/visual |
| Provenance | SimulatorArchive отдельно от NativeArchive; durable private catalog GUID/context, actual positive private IDs, full source/target guards, immutable file publication/pointer CAS, independent native probe и required persons/links evidence реализованы. Stand повторная печатная форма имеет group editor reservation и отдельную immutable replacement history | Desktop/view composition и whole-stage runtime/fault/UNC/GUI acceptance pending; simulator receipt не разрешает native checkpoint. Registered unmodified stand fax source/required association implemented; native file/acquisition capability-gated |
| Stand viewer | StandDocumentPageRenderer: one current immutable working source, lazy page/thumbnail renders, exact context/root/pointer and full source rechecks; Application retains ReadOrigin and native renderer rejects simulator before IO | Desktop MVVM composition and full runtime/close/revocation/corrupt-file/UNC/large-file acceptance pending. Full-page pixel cache remains off |
| Creation review | Pure DocumentCreationRules и bounded async DocumentCreationReviewService: separate normalized candidate, local business day, current creation facts, explicit confirmations/recheck; без fictitious persisted DocId=0. SqlDocumentCreationFactsReader сохраняет разные original any-person/country views и TOP1 meaning | Reader implemented; new B13 SQL/functional acceptance ещё pending. Type/template/Similar/source/fax admission и visual не завершены |
| Template/save choices/type defaults | Immutable application-session template, original checkbox dependencies, bounded preference service and SQL provider: per-dialog sp_Настройки, original scoped-view two/three-column update, forced message field omitted. Current one-type reader and explicit original protection/custom-name defaults | Desktop/follow-up composition and runtime acceptance pending; no native save capability implied. [Source assignment](document-save-defaults-assignment.md) |
| Creation Similar | Separate new-document query and bounded async service; exact original sp_ПохожиеДокументы scalar types/omissions/ID0, bounded sequential DataAccess read, CSV100/full-result4096 fail explicitly, visible-only metadata after original result | Desktop selection/recheck and SQL/runtime acceptance pending. Existing B11 extended adapter not replaced. [Source assignment](document-creation-similar-assignment.md) |
| Optional native follow-ups | Immutable options/Yes continuation, verified completion/provenance gate, template/preferences; existing Work/property adapter bound to authenticated actor and concrete Dispatcher/owned-message handoff. Source Work checkbox transitions, explicit user Cancel vs failed/uncertain send and reentrant close are separate; bounded sequential interactions and safe typed logging | Root navigation/form/window/save wiring and stage acceptance pending; no native save capability. [Source assignment](document-save-followups-assignment.md),DIV-125 |
| Production file save | Контракт original procedure/nontransactional DataAccess установлен; UnavailableNativeDocumentSaveBoundary явно отказывает до preparation/SQL и не подменяет native result симулятором | Нет master/native source и proven in-place CAS: unavailable до достоверной спецификации; никакого пробного EXEC или DDL |
| Original nonquery execution | Additive DataAccess API для одного exact stored-procedure ExecuteNonQueryAsync, исходных параметров/omissions и наблюдаемых outputs при failure/cancel; общий deadline/логирование без values | Compilation прошла; native save не подключён. Runtime output/error/transaction tests входят в общую test phase B13 |
| Original RPC descriptors | Pure SQL-provider builder сохраняет full insert и reduced file-update matrix, unqualified procedure name, driver size inference и positive Int32 observations без coercion | Никакого EXEC; CopyImage/move/replication требуют отдельного proven route. Wire/runtime tests ещё pending |
| Merge/delete | Source UI/wrappers/image/form/trigger restrictions прочитаны; portable merge choice and Yes-only conflicts(DIV-126). Distinct finite image-deletion workflow/one-shot MVVM, whole-baseline recheck, standalone same-CAS current-row removal and immutable historical proof preserve content ownership; exact-ID read-only recovery, source earliest-saved printed-main choice and explicit source RPC descriptor | Native image journal/deleted-row/current-document proof/wiring pending; unavailable before SQL. Full master merge/delete/form contract absent, no fabricated transfer. Stand logic not yet runtime/GUI accepted. No physical deletion/undo/property save before unavailable merge |
| Desktop | B12 dirty guard сохраняет рабочую копию; Prepare не считается Save | Source-shaped AddDBDoc/SavePart/Similar/recovery MVVM views после всей логики; затем полный stage tests/finite GUI/debug |
| Creation dialog state | Portable DocumentSaveViewModel: opaque local source or exact borrowed editing capture, separate raw/normalized draft, per-dialog native preferences/template or explicit stand choices, current type refresh, separate requisites/archive-options transition with exact warning acceptance, fresh type/facts recheck, native-only Similar metadata command, input freeze, one submitted action, expected-backend complete gate and exact recovery-only unknown state | Concrete WPF composition/source visual and whole-stage tests/GUI remain pending |
| Existing rendition state | DocumentRenditionSaveViewModel captures NewImage/PrintedForm/ReplaceImage/CopyImage, whole source/destination/link baselines and one OperationId; exact current admission/confirmation/recheck, once-only submit, expected backend/required/known-target checks and recovery-only partial/unknown state. EditorArchiveSaveIntent captures all/selected/fragment graph order/revision without mutation; creation can borrow it | Compilation only; concrete desktop and full stage acceptance pending. No automatic remainder replacement/acquisition deletion/dirty checkpoint; native master/CAS, duplicate printed deletion and fax capabilities remain gated |

Standalone owner slice05.10.2026: actual private allocation and durable dispatch
intent, immutable file publication then pointer CAS, exact read-only native reopen,
one-shot finalization barrier, ordered person/link evidence and read/source adapters
implemented. Original reduced replacement recovery keeps captured printed/storage
facts instead of insert defaults; no additional SQL parameters/writes. All125 DIV
fingerprints and migration-plan consistency matched. Focused format/verify and full
Release build0warnings/errors9.74s passed;7existing architecture/native source-copy
and TIFF preparation regressions PASS/0SKIP6s. These are existing regressions,
not new B13 functional/fault/UNC/GUI acceptance. Viewer/desktop, acquisition/deletion
capabilities and whole-stage validation remain pending; native master/CAS remains
unavailable. Catalog/read-only property adapter cannot authorize a native checkpoint.

Сборка этих classes не доказывает работоспособность сохранения. Новые B13 tests
ещё не пишутся: сохраняется установленный порядок stage logic → visual → tests/GUI.
Существующие architecture regressions разрешены. Реестр B13 InProgress; B20 и
вся миграция не завершены. Отдельная тестовая публикация не обновляется этим кодом.

Проверка первого logic-среза 05.10.2026: focused `dotnet format` и verify прошли;
Release build всей solution — 0 warnings/errors (последний прогон2.38s); четыре существующих
architecture tests — PASS (0 SKIP). Предыдущий session/host/architecture прогон:
28 PASS (0 SKIP). Migration-plan consistency — 21 областей,
42 сценария,30 StandVerified/0 production parity. Новые B13 functional tests/GUI
не выполнены и этими результатами не заменяются.

Дополнение local preparation и failed-RPC ID retention проверено compilation;
это Application logic без выполнения SQL. Concrete native dispatch, durability
передачи artifact и функциональная приёмка по-прежнему pending. Stand staging
реализовано отдельным logic-срезом, но ещё не выполнялось на SMB/GUI.

[Первый аудит DIV/DataAccess](../audits/div-dataaccess-contracts.md) выполнен до продолжения
этапа. Пользователь затем уточнил правило: server-visible access patterns сохраняются,
DIV допустимы в этих границах; новые column writes запрещены. Исторические17 differences
не следует автоматически называть17 нарушениями нынешнего правила. Исправления
earlier SQL adapters возобновлены последним поручением пользователя: сначала явные
нарушения server-visible patterns, затем продолжение B13. Каждый native path
требует source-based evidence; массового отката всех исторических differences нет.

Срез stand staging 05.10.2026: focused format/verify, full Release build
(0 warnings/errors,11.50s), четыре architecture regressions (4 PASS,0 SKIP,24ms)
и migration-plan consistency прошли. Реальная передача по SMB, crash/retention
и GUI ещё не проверялись. Сам stand-staging срез не меняет earlier SQL adapters.
Последующее поручение пользователя возобновило исправления DIV-033/034 отдельно;
их источники и проверка отражены в [актуализации аудита](../audits/div-dataaccess-contracts.md).

Следующий срез05.10.2026: current creation fact reader реализован и build-checked,
без новых B13 functional tests (общая phase ещё не наступила). Восстановлены
native manual rule RPC и enabled replication RPC;41 existing/fix-focused tests
PASS/0 SKIP. Existing folder-rule simulator GUI завершён44.4s, unexpected dialogs0,
actual exit; это не native save/copy acceptance. Desktop initial settings Load
теперь вызывается до Work/notifications без eager catalog pages. Full Release
build0 warnings/errors,7.53s. Source-shaped B13 visual и полная приёмка pending.

Срез template/preferences/type/creation Similar05.10.2026: focused format/verify
и full Release build прошли (0 warnings/errors,11.42s);42 existing architecture/
logging/compliance/startup regressions PASS/0 SKIP,1s. Plan consistency также
прошла. Это compile/общие regressions: новые SQL/settings/Similar, durable save,
fault/GUI acceptance B13 ещё не выполнялись. DIV-124 source bit/bool fix записан;
native server file/master и existing B11 own matcher не объявляются восстановленными.

Срез original required finalization05.10.2026: Application orchestration и SQL
ports реализованы, typed partial exception/journal uncertainty не теряют verified
mask. Focused format/verify и full Release build PASS0warnings/errors5.53s;
42 existing architecture/logging/compliance/startup regressions PASS/0SKIP1s,
plan consistency PASS. Это compile/общие regressions: original SQL effects,
fault/cancel/SMB/native save и B13 GUI ещё не проверялись. Native master capability
остаётся unavailable; этот adapter не подключён к production Save.

Срез optional follow-ups05.10.2026: captured original choices и complete native
provenance gate implemented, DIV-125 recorded before behavior change; typed
bounded Work/message/navigation/form ports остаются без concrete desktop wiring.
Focused format/verify, Release build0warnings/errors4.13s и42 existing architecture/
logging/compliance/startup regressions PASS/0SKIP1s;125 DIV fingerprints matched.
Native/simulator functional/GUI acceptance B13 ещё не выполнялась. Следующий
logic-срез — standalone server-file simulator/canonical catalog/recovery, затем
оставшиеся admission/acquisition/merge/delete routes и source-shaped visual.

Standalone canonical-file logic05.10.2026: отдельный filesystem worker command и
StandDocumentSaveFiles реализованы по [заданию симулятора](document-save-simulator-assignment.md).
Exact sealed stage/root/archive/operation → immutable Saved content + private
Copying/FileCreated/Sealed ownership; streamed copy, fsync и independent bytes/hash
verify. Stage/preparation cleanup не удаляет canonical file. Interrupted copy не
replay; явное удаление требует private ownership и отдельного catalog решения.
SQL/native IDs и business request отсутствуют в техническом worker. Canonical
catalog/server identity, reopen, finalization, runtime/crash/UNC/GUI acceptance ещё
pending; этот срез не означает успешный SimulatorArchive save или production parity.

Проверка canonical-file logic: focused format/verify PASS, full Release build
0warnings/errors24.91s,42 existing architecture/logging/compliance/startup
regressions PASS/0SKIP1s, plan consistency PASS. New B13 functional/crash/UNC/GUI
tests пока не выполнялись; stage остаётся InProgress.

Проверка original write targets05.10.2026: SetDocPersons native target исправлен
с physical table на original **vwЛицаДокументов**, shared ordered builder с B11.
Это source-based defect fix ([задание](document-properties-pattern-restoration.md)),
не новый B13 functional test cycle. B11 restoration82 regressions/finite native
GUI прошли; целиком B13/runtime stand canonical save по-прежнему pending.

Private canonical-catalog storage logic05.10.2026: PrivateStandCatalogProtocol/Host and internal ProcessStandSaveCatalog implemented according to [technical assignment](document-save-private-catalog-assignment.md). Two-MiB opaque payload, private four-MiB base64 exchange, exact request/EOF/exit, marked per-user/TEMP root, cross-process lock, full-record SHA256 CAS and fsync before same-directory replacement. Finite parent queue/deadlines and safe object formatting; no SQL/native save/dirty reset. Runtime/crash/ACL/limits/restart acceptance is pending the whole B13 test phase. Business catalog allocation/intent/publication/reopen/finalization and desktop integration remain next logic slices, not claimed complete.
Validation of this technical slice: focused format/verify passed, final full Release0warnings/errors6.27s; existing architecture regressions4PASS/0SKIP19ms; plan21areas/42scenarios consistent. No new B13 functional/worker/crash/UNC/GUI tests or production parity claimed. Next: strict mapped business catalog, simulator provenance and durable identity/intent/publication/reopen/finalization.

Strict standalone mapping logic: explicit SimulatorDocumentContext and internal StandSaveCatalogRepository/models enforce configured namespace/actor/archive/root, bounded metadata/references, exact operation capture and monotonic phase/actual required-group proof retention across whole-record CAS. Compilation passed0warnings/errors12.10s; runtime validation remains pending whole B13 test phase. Allocation/admission/file dispatch/reopen/finalization and desktop integration remain next logic slices.

Mapped catalog slice validation: focused format/verify passed; full Release0warnings/errors13.63s, existing architecture4PASS/0SKIP20ms and plan21areas/42scenarios passed. Final indexed document/image reference check also compiled after avoiding repeated full image scans. New B13 runtime/functional tests remain deferred to the whole logic/visual phase. Actual allocation/admission/dispatch/reopen/finalization wiring remains next.

Creation-dialog MVVM slice validation: focused format/verify passed, full Release
0warnings/errors7.99s; existing architecture/MVVM/viewer regressions37PASS/0SKIP1s.
Opaque selection ownership, frozen review, exact warning confirmation, one-shot
submission, recovery-only unknown state and reentrant close/drain compile together.
Stand renderer now preserves typed revoked-access/stale-source failures for the
viewer. No new B13 functional/GUI acceptance claimed; type/defaults/template,
remaining save routes and concrete desktop composition continue next.

Defaults/requisites integration validation: focused format/verify passed; full
Release0warnings/errors4.71s,37existing architecture/MVVM/viewer regressions
PASS/0SKIP1s and migration-plan consistency passed. Native settings/template and
Similar are composed explicitly; stand type reader/options stay independent.
New B13 functional/GUI tests remain scheduled after all logic and visual.

Standalone save desktop slice validation05.10.2026: focused format/verify passed;
final full Release build0warnings/errors6.29s. Existing architecture/MVVM/editor
state/session/host and logging/compliance regressions97PASS/0SKIP/0FAIL,2s.
Plan consistency passed. Local-file and edited-fax save desktop composition is
compiled, with portable command/lifetime state and finite owned child dialogs.
These checks do not establish new B13 worker/fault/recovery/UNC/GUI acceptance;
whole-stage supported logic, remaining desktop routes and acceptance are pending.
The independent B14.01 output-planning assignment is reserved for the second
agent; it does not complete B14 or change B13 ownership.

Selected-page/remainder slice05.10.2026 follows
[subset assignment](document-save-subset-assignment.md). Domain captures both
metadata recipes in current included order, preserving remainder source choices
and annotations without resurrecting excluded pages (DIV-128). Portable one-based
range/multiple chooser rejects empty/all-page SavePart. The shared editing queue
encodes selected/remainder outputs sequentially from one revision and transfers
each candidate before validation. A separately bounded Application owner retains
the remainder beyond first-save cleanup; exact completed journal proof is required
for readiness. Explicit discard requires Completed/Aborted proof and finished
preparation; unknown outcomes and failed disposal retain ownership. Stand runtime
exposes this owner and refuses provider shutdown while pending outputs exist.
Normal ownership is implemented; restart remainder reconstruction, concrete second
save/show-copy actions and source-shaped desktop composition remain pending.
The pure native remainder descriptor preserves full DocImageInsert parameters,
omissions and local time; it makes no SQL call and does not enable native mutation.
Whole B13 visual/tests/GUI remain pending; no stage-completion claim.

Validation of this slice: focused format/verify passed; final full Release build
0warnings/errors8.52s. Existing architecture/MVVM/editor-state regressions35PASS,
0SKIP/0FAIL2s. Migration plan consistency passed and128 section fingerprints
matched. New remainder/deletion/save/SQL/UNC/GUI acceptance has not run.

The continuation now has portable Save/Don't save/Open copy state with actual
handoff acknowledgment; retry after a transferred copy only resolves remainder
cleanup, never repeats first save or opens another copy. Save-to-original remains
explicitly unavailable pending its original full protocol. An independently
encoded copy owns its new lease and finite lazy preview lifetime; original
remainder and copied windows separately block provider shutdown. Failed candidates
are retained before validation, capacity is bounded, and service/view close joins
owned tasks. Editable local-copy/desktop window composition remains pending.
Free page text now keeps the raw draft, unions valid duplicates/overlaps in linear
time, and rejects malformed/out-of-range terms without source clipping (DIV-129).

Validation: focused format and verify passed; final full Release0warnings/errors
6.63s. Existing architecture/MVVM regressions21PASS/0SKIP/0FAIL1s after the shared
command close fix. Plan consistency and129 exact DIV fingerprints passed.
These are existing checks; new B13 copy/cleanup/ownership/GUI tests remain pending.

Stand-only second-save logic now has a separate prepared-remainder source, pinned
fresh current image/document review, actual owner-free reservation(DIV-130), one
second submit and exact readonly recovery. Preparation borrows only the file owned
by the exact submitted request, without disposing it on coordinator cleanup.
Unknown second outcomes additionally block remainder discard; exact Completed/
Aborted journal proof or an actual pre-admission rejection permits cleanup.
Reopened decision state retains the observed second result. The first completed
save remains independent; no old editor checkpoint, source cleanup or native RPC
is inferred. Native builder explicitly rejects this stand source. Private stand
replacement confirms metadata/persons without rewriting them; empty readonly
person selection no longer blocks a file-only replacement. Original full native
remainder/main capture, durable remainder restart recovery and desktop windows
remain separate capabilities. Whole-stage supported logic/visual/tests/GUI pending.

Validation of second-save wiring: focused format/verify passed; final full Release
0warnings/errors5.79s. Existing architecture/MVVM/editor-state regressions35PASS,
0SKIP/0FAIL9s. This is compilation/existing regression evidence, not new B13
stand source-replacement, fault/recovery, UNC, GUI or production acceptance.

Image-deletion logic slice: standalone current metadata removal and immutable
historical proof share one private whole-record CAS; canonical ownership/files
and previous save proofs are retained. Exact-ID recovery is read-only, deleted
IDs cannot reappear, main/signature/last-content/history checks remain separate.
Portable one-shot confirmation/recovery and shared-editor reservation(DIV-127)
compile; runtime drains commands/reservations before dependencies. Source-proven
native finalization correction removes person DML from reduced replacement and
empty full insert; unknown native CopyImage is refused before effects.
Focused format/verify passed; final full Release0warnings/errors8.85s. Existing
architecture/MVVM/shared-editor/stamp regressions53PASS/0SKIP/0FAIL,2s; earlier
content/state regressions60PASS/0SKIP/0FAIL,9s. These do not exercise new B13
deletion/SQL/worker/crash/UNC/GUI behavior; whole-stage acceptance remains pending.

Concrete native continuation slice: source checkbox transitions, current-actor
Work/property bridge and Dispatcher/owned-message adapter compile together. Actual
user close is separate from owner drain, failed/uncertain send and deadline;
confirmed send closes and joins its existing mailing-list children. Reentrant
close publishes one observation before cancellation callbacks. Root save/window/
navigation/form composition and whole-stage acceptance remain pending. Focused
format/verify passed; full Release0warnings/errors5.85s; existing architecture/
MVVM/message/Work regressions59PASS/0SKIP/0FAIL,5s. No new B13 tests or GUI claimed.

Existing/editing-source slice validation: focused format/verify passed, full
Release0warnings/errors5.67s;66existing architecture/MVVM/editor-state/host
regressions PASS/0SKIP2s. Graph publication/crop/source identity guards and
existing-target modes compile; actual B13 save/UNC/GUI acceptance is still pending.

Standalone runtime composition now connects preparation/staging/journal/save queue,
stand editing registry/current access, explicit author/type fixtures and lazy content
renderer without SQL or native optional adapters. Its private deferred source
accessor resolves the construction dependency cycle before exposure. Close refuses
dirty drafts before disposing dependencies and never removes durable evidence.
Creation captures original-storage/link baselines and the full required mask.
Early queue/cancellation and absent-journal results now remain uncertain; duplicate
known tasks join even during cancellation, without relabelling old effects NotStarted.
Validation: focused format/verify passed, full Release0warnings/errors3.04s and
66existing architecture/MVVM/editor-state/host regressions PASS/0SKIP2s; plan
consistency passed. No new B13 runtime/UNC/GUI/fault tests claimed. Remaining
logic/capability gates and source-shaped desktop composition continue next.

Merge/delete portable review slice05.10.2026: source-shaped signed/EForm/default
survivor choice, pending first-description capture and explicit Yes-only conflicts
compile without exposing a merge/delete executor. DIV-126 is recorded; unavailable
master is not called and no property write is added. Focused format/verify passed;
full Release0warnings/errors21.59s. Existing architecture/MVVM/property/signature
regressions92PASS/14SKIP/0FAIL; skipped SQL cases do not establish server parity.
New B13 functional/GUI tests remain scheduled after all logic and visual.
