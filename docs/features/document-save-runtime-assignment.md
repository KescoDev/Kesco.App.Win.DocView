# B13 — standalone runtime composition

Assignment before code05.10.2026. Follow the original save routes and
[stand authority](document-save-catalog-owner-assignment.md),
[file simulator](document-save-simulator-assignment.md),
[viewer](document-save-viewer-assignment.md) and
[desktop state](document-save-desktop-assignment.md).

Compose one explicit standalone namespace without a SQL executor/store or native
session/follow-up adapter. Trusted configuration pins actor/archive/marked stand
root, private catalog/journal/artifacts and temporary editing workspace. Validate
all shapes before IO; native master/CAS remains unavailable. The factory opens or
initializes the private catalog before publishing its SimulatorDocumentContext.
This does not prove archive availability or production parity; first staging/probe
still checks physical root ownership and canonical content.

The concrete provider/catalog dependency cycle is resolved only inside Infrastructure:
the durable artifact store captures a private deferred provider accessor; all
objects are synchronously assembled and the accessor bound before public exposure
or save tasks. Reading/verifying persisted artifacts never needs that accessor.
The provider receives the actual stand boundary from construction, so simulator
IDs cannot fall through to native path discovery. No mutable global dependency,
public rebinding, lazy SQL fallback or constructor filesystem work is introduced.

Runtime owns shared standalone editing registry/provider, save queue/preparation,
staging, journal and lazy renderer. Property/creation/type/access/content services
borrow those adapters; full-page caches remain disabled. The fixture directory may
provide an explicit annotation-author label, never a native employee lookup.
Unavailable fixture identity denies annotation changes. Optional native Work/mail/
form/settings/template actions are not substituted: complete stand saves remain
complete with a separate CapabilityUnavailable follow-up when such choices exist.

Caller closes/drains presentation views before runtime shutdown. First close the
editing registry; a dirty/unknown draft refusal preserves provider/save/renderer
resources and allows explicit decision and retry. Then stop/drain save queue,
renderer and provider in order. Stage/private/canonical durable evidence is never
deleted merely because the runtime closes. Startup failure drains only constructed
temporary owners, never resets catalog or recursively deletes configured roots.
Use shared safe logging with closed operation/outcome/type/timing, without paths,
captions, properties, hashes, payloads or raw exceptions.

Whole B13 functional/fault/restart/UNC/large-file/finite GUI acceptance follows
remaining logic and legacy visual. Assembly/source analysis or compilation alone
does not prove save or reopen; missing native contracts remain explicit gates.

## Early cancellation and missing-journal uncertainty

Confirmed coordinator defect found during composition: queue deadline or cancellation
while reading an existing operation's journal was labelled NotStarted/no-effects.
The old durable operation may already have dispatched. Return OutcomeUnknown with
only local Accepted observation and captured backend/required mask where available.
An absent recovery journal also cannot prove no effects; return explicit uncertainty,
not a replayable NotStarted receipt. Never make a second journal/provider/write call
to infer rollback. Dialogs retain the exact operation and recovery-only state;
missing-journal explanation may be shown without granting native success/cleanup.
Include queued/cancelled reused-ID and missing-journal cases in the whole B13 test
phase after remaining logic/visual. Existing regressions remain permitted now.
