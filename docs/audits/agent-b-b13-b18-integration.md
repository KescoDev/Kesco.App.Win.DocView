# B13/B14 ↔ B15–B18 integration checkpoint

2026-10-08. Branch `codex/agent-b-b13-b14`. Implementation continues; this
document records exact integration history and scoped evidence, not whole-package
or native production acceptance.

Accepted A source: `2c02b540d599e7bebb695ae05d3bc891da826570`, as fixed by the
coordinator's 2026-10-07 review-fixes acceptance. Ordinary merge
`f77fcacf36f566853af4008391eb2218b2a67ced` has parents:

* B `e3021a8d0c97d57c87fce2037232e34f0d0ab330`.
* A `2c02b540d599e7bebb695ae05d3bc891da826570`.

The three conflicts were coordinator documents: both agents' `00-START-HERE.md`
and `docs/tasks/coordination-state.json`. Each retained the newer coordinator
state from `a634897`, including accepted A fixes and the new independent editor
audit. A's older correction-active state was superseded. There were no product
conflicts. Existing earlier merge history remains intact; no moving A HEAD was
imported. Guard authority remains unchanged, with StandLeaseGuard blob
`8012ceb658a2d445f279dddeae4716f2b10674f1` matching `438ee53`.

Verified connections:

* Finished native local artifacts → A Mail/Print workflows: borrowed exact open
  streams and release callbacks; independent transport rights, late revocation,
  partial cleanup and Unknown without replay. Five bridge cases pass.
* A incoming held file → existing B13 preparation/capture/save: no source path
  reopen and no new save store. Correlated original journal recovery checks exact
  actor/backend/capture before probing. Native TIFF/PDF held-handle cases pass.
* B13 cleanup remains visible after business commit. Locked-stage restart test
  confirms one publication, retained source hash and eventual original cleanup.
* Main-menu factories for mail, print, history, fax and incoming open in explicit
  demo context. Incoming actually saves to its private archive through B13;
  ordinary repeat is disabled. Parent awaits actual child close.

Evidence is retained outside Git under `%TEMP%/docview-b-b13-b14-tests`:
`delivery-local-final.trx` (14 pass), `b13-b14-safety-native.trx` (188 pass),
`accepted-a-b13-bridge.trx` (151 pass), `held-import-final.trx` (5 pass),
`b13-cleanup-owner-final.trx` (39 pass). Runs overlap; counts must not be summed.
Latest Release WPF/helper build and focused Core format verification pass with
zero warnings/errors. Main-menu GUI evidence is
`%TEMP%/docview-b-incoming-connected-24be7087aa8b412786c1e31aa77f5ac9`:
Success=true, NativeExitCode=0, ActualIncomingB13Save=true,
IncomingReplayDisabled=true, ParentDrainedMailChild=true, SqlWrites=0.

First failures remain in TEMP: async held-handle import required object-based
ReOpenFile; acquisition fixture omitted a required warning acceptance; early GUI
selectors confused duplicate peer traversal and native file-dialog element types.
Corrections preserve admission, guards and actual-close requirements.

Open implementation and external gates are enumerated in
[implementation](../features/b13-b14/implementation.md). In particular, native
archive fresh facts/audit/metadata mark, native fax authority and Print Return, incoming
app-restart selection and multifile merge are not accepted by these proofs.
EWS/UDC/printer/scanner/fax server and original native master/file contracts stay
gated. No schema/column checks, production writes or cache-default changes.

Later private fax integration: `fax-incoming-composition-final.trx`, 10 pass,
includes actual B18 FaxSaveWorkflow → B13 association and unchanged originals.
GUI `docview-b-fax-connected-877cd42ce835438c808726b78403364d` confirms the main-menu
fax disappears from unsaved rows only after actual B13 save; existing incoming,
local output and parent drain also pass. NativeExitCode=0,
ActualFaxB13SaveAndAssociation=true, SqlWrites=0. B's composition uses A's original
fax view/model and additionally owns/drains the B13 runtime. Public additive
CaptureFaxOperationId was published before implementation at `67e9893`.

## Final B-owned connected scope — 2026-10-08

The later checkpoint `a266051` replaces the former single-held-file restriction
with an ordered up-to-sixteen-file native batch before one B13 submission. Exact
bounded current-user protected capture and pending cleanup live in the original
B13 journal. The main incoming view discovers/probes the original operation on
app restart before exposing new input; no second save store or name-derived
authority. `acquisition-durable-cleanup-final.trx`:39 pass. Actual two-process
main-menu proof `docview-b-incoming-restart-871469255d564262942263e94355fbf0`
passes with the original name unavailable, one canonical image, preserved source,
both exits0, no SQL and successful lease release.

The final changed producer/review cases pass64 in
`archive-udc-review-final.trx`: actual TIFF/PDF metadata marks/read-back, original
audit/Unknown retention, fresh Download rights/current full facts, original
finished borrow/cleanup retry, and held inspected UDC Return through A's original
UdcReturnWorkflow/B13. Legacy second filename number maps to printed-form ID,
not document type. Type0 creates NewImage, positive type creates the matching
PrintedForm with current document type unchanged. No callback/path guessing or
simulated print receipt activates Native Return. Only configured successful
printer job/profile/inspected output can grant that authority.

Connected stand archive reviews show the original survivor/description choices
and known metadata, reread both full targets, and return explicit unavailability
for missing master/full transfer/trigger capability. Document and electronic-data
deletion prompts are separate; no property/SQL write or simulated success follows
review. Actual image deletion and its historical recovery remain reused.

Remaining A/coordinator contract follow-up: generic DeliveryCoordinator currently
accepts only Accepted during reconciliation. A proven B13 NotStarted with formerly
retained cleanup consequently remains conservative after cleanup. B exposes the
original proof/cleanup and does not fake Accepted or edit A-owned consumers.
Native origin/principal/audit/destination, master/file CAS, EWS/UDC/scanner/fax/
browser/SQL2008R2/production acceptance remain exact gates. Unsupported output
backends stay unavailable; settings/cache/schema-check decisions are unchanged.
The final exact source, GUI observations and scoped receipt list are pinned in
[B handoff](agent-b-b13-b14-handoff.md) and its JSON companion. Earlier checkpoint
counts overlap and are not a rerun or cumulative total for this final source.
