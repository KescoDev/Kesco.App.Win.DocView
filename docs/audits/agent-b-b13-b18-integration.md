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
