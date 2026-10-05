# B13 — editing an unarchived acquisition without fabricated archive identities

Assignment05.10.2026 before code. Legacy cda8bc4, CP1251:
SaveToArchiveComponent.Save65–116 uses the displayed acquisition. Its modified fax
branch77–81 creates a temporary filename then immediately returns, performing no
save. DocControl/private image editor provide rotate/crop/pages/notes separately.
DIV-133 recommends completing the original full-insert/fax-association route with
actual owned prepared content; native file capability remains unavailable.

## Ordered implementation

1. Separate current private-edit authorization from archived metadata in the existing
   DocumentEditingSession. Keep the established archive factory, signature guards,
   baseline comparisons, stamp/save contract and tests intact. An internal authority
   strategy supplies current availability. Archived strategy calls the original
   DocumentEditingAccessService; acquisition strategy reads exact source provenance.
   No fabricated DocumentPropertySnapshot/ImageId/DocumentId or nullable SQL mapping.
2. Acquisition session exposes a distinct immutable AcquiredFaxDocumentSaveSource,
   not an archive baseline. Archive-only stamp/save requests reject it before effects.
   Reuse the same Domain graph, bounded queue/history, annotations, import/render/
   output protocols, notifications, current-author checks and explicit source lease
   ownership. No duplicate editing engine or cache enablement.
3. Optional source-authority port rechecks original registered facts/source descriptor
   and current unassociated status without reopening/copying the file on each action.
   Stand boundary owns actual catalog/actor/descriptor/seal checks. Current working
   lease is immutable/guarded independently; native authority is not simulated.
4. A dedicated finite acquisition factory rechecks authority → opens a fresh actual
   owned source lease → validates original format/pages/bytes/hash → rechecks →
   transfers lease to session. Before transfer, factory cleans only its owned lease;
   afterwards, late cancellation cannot abandon the running session. No archive
   registry key is manufactured. Rewriting signed archive sources remains blocked.
5. Add a separate bounded shared acquisition-owner registry keyed by actual origin/
   source GUID. Common views borrow it; one source has one draft/revision. Registry
   reserves exact draft/revision for B13 output transfer and observes conditional
   save/discard/cancel before close. Refusal preserves runtime dependencies.
6. Add a distinct edited-acquisition save source carrying original immutable fax
   capture plus draft/revision. Request validation, stand admission and finalization
   preserve exact original source/fax binding. Preparation uses this same editing
   consumer and transfers output ownership to the existing save preparer before
   validation. Original source seal is not mistaken for output descriptor. No dirty
   checkpoint/cleanup follows positive IDs alone; required completion/recovery owns
   actual dispatch evidence. Edited content never creates an archive source baseline.
7. Preserve native full insert/printed/remainder typed RPC parameters and original
   two-column fax association. No new DB column, transaction, source-delete workflow,
   status write or file-CAS claim. Unknown native routes stay gated.
8. Extend portable shared editor/save composition for typed acquisition identity;
   archive-specific commands remain hidden/unavailable. Concrete WPF acquisition and
   save layout follows after all available B13 logic, then tests and finite GUI.

## Acceptance after logic/visual

### Common editor/view lifetime detail before step8 code

Introduce a small borrowed-draft Application interface for actual DraftId/Lifetime/
Execute/Subscribe only; both existing archive owner and acquisition owner implement
it. The presentation host keeps separate archive-image and acquisition-source maps
under its same bounded context-owned queue. A view has a common draft handle and
an optional actual archive key or original acquisition source, never a fabricated
key. Existing archived public entry points keep their behavior and guards.

Reuse last-view review/conditional close and collect-all-before-close shutdown for
both maps. Draft review supplies nullable archive key plus original acquisition;
the WPF owner resolver handles both explicitly. Signature preparation always refuses
acquisition identity; archive scope signing scans archive entries only. Host close
calls the correct registry, retains refused/failed registrations, and lets the root
combined registry own final artifact teardown. Multiple acquisition views share one
draft with independent page selection/viewport and subscription lifetimes.

The common editor ViewModel sends all page/render/annotation commands through its
borrowed draft. Archive capture/navigation/signature reject absent archive identity
before accessing it. A separate metadata-only CaptureAcquisitionSave captures
SaveAll at the exact current published graph revision, verifies at least one included
page via the existing graph policy, and creates EditorAcquisitionSaveIntent. It never
captures a subset, performs output/IO, resets dirty or grants save authority.

### Edited save transfer detail before step6 code

This slice enables SaveAll of the current included acquisition graph only. Explicit
page subset/fragment/retained remainder stays unavailable until the separate legacy
SavePart fax contract is assigned; do not silently associate a full acquisition to
an arbitrary fragment. Format/output policies remain captured and independently
verified. Source metadata and encoded output are separate identities/descriptors.

Use a distinct edited-fax source (actual draft/revision/original registered source),
with the common exact acquisition binding helper for admission/allocation/fax proof.
The child registry serializes output transfer with close/open; page consumer validates
original source plus exact graph before generating new independently owned output.
Immediate receiver registration survives every later cancellation/validation error.
Archive-only signatures/stamps/baselines remain archive-only; native SQL stays gated.

Publish a bounded immutable local occupied-source hint before acquisition factory
open and retain it through actual close. Unmodified fax save rejects an occupied
source to avoid ignoring edits. Never await child queue while holding the boundary
gate (factory authorization uses that gate). Actual Reserved source operation denies
new acquisition authority, closing the last-review/open race without DB fields.
Hints deny conflicting local actions; they never grant SQL/file authorization or
cross-process editor claims. Private catalog CAS/current source facts remain authority.

Pass edited capture/selection through the existing portable new-document dialog;
original transfer date/defaults remain separate from document date. No picker
substitution, automatic retry, source discard or dirty checkpoint on positive IDs.

### Shared acquisition lifetime detail before step5 code

Use an acquisition-specific borrowed owner (actual source/draft/lifetime), never an
archive OwnerKey. A single bounded16-job consumer serializes open/conditional close
for at most8 sources. Each task includes queue wait in its five-minute deadline;
direct page edits remain on each session's existing queue. Compare business source
identity/descriptor/facts, ignoring the incidental read-capture correlation GUID.

Bind the child group once to the actual archive registry at root composition. The
parent's close-admission flag rejects new acquisition openings/preparations. Parent
shutdown queues the child's clean-draft close behind already accepted openings,
before marking the overall registry disposed. Child group close does not dispose
its queue: dirty/unknown/stale refusal reopens the parent and retains both groups'
dependencies. Only successful overall runtime shutdown disposes the empty child's
queue. This prevents an already disposed archive registry after acquisition refusal.
Conditional session close rejects late edits and never turns dirty state into implicit
discard. Factory transfer is recorded by registry before any handle publication.
Startup failure drains the constructed child; no source/canonical evidence removal.

Actual unarchived IDs absent; archive guards unchanged; modified/unmodified source,
rotate/crop/page order/import/notes/output parity; exact revision capture; wrong actor/
namespace/descriptor, late association, revoked access; signed archive still refused;
bounded ownership/queue/cancellation/output transfer; shared views/dirty close;
partial save/crash/restart; native SQL matrix unchanged; large TIF/PDF/UNC and finite
GUI. Factory compilation is not working edited-fax save or production parity.
