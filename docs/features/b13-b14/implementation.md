# B-B13-B14-01 — implementation map

Initial inspection at assignment `e6b7261`, after exact `e83cb9a` scoped merge
validation. This is an implementation inventory, not a new parity claim.

| Area | Reuse already present | Work in this package / remaining gate |
| --- | --- | --- |
| Save phases and recovery | DocumentSaveCoordinator, private journal/staging, stand boundary, explicit completion, unknown retention | Preserve one dispatch and exact trusted recovery; connect supported entry points without native/simulator identity mixing |
| New/printed/existing image and subset/remainder/copy | StandDocumentSaveRuntime, current save/rendition/image workflow desktops and acquisition owners | Verify connected paths; reuse rather than rebuild save engine |
| Archive merge/document/form delete | DocumentMergeRules and choice VM, image deletion service | Full transfer preview/execution and native master contract remain separate; no invented sp_Delete_Документ |
| Finished output ownership | ProcessEditingArtifactProvider.Borrow and FinishedDocumentSaveArtifactBorrow | Seam exists; implement technical B14 consumer transfer, no second store/path reopen |
| Planning/review and local disk transport | OutputSelection/Plan/Review, DiskOutputWorkflow, FinishedDiskOutputArtifact, LocalDiskOutputPublisher | Connect preparation, fresh facts and actual user-facing workflow; retain collision/partial/unknown/quarantine semantics |
| Native archive release | DocumentReleaseAdmission, exact rights/reason/five-column audit adapters | Fresh full source facts and actual mark bytes must precede archive enablement; positive DTO/ID is not proof |
| Options/annotations/stamps | Existing shared editing graph and native worker | Reuse physical output, verify real bytes/reopen; settings remain a separate action |
| Email/Print/Acquisition/Fax | A owns new B15–B18 consumers/factories | Keep existing producer signatures compatible; integrate only a recorded published A SHA with handoff |
| Shared startup/menus | Program/MainWindow and save/editor composition now owned by B | Expose supported commands in real composition, with explicit unavailable capabilities |

Source references: B13/B14 migration plan, L13/L14 legacy analysis, ADR0007,
document-save-progress, B13-FBR and B14-IG1/IG2 handoffs, current output-filesystem
integration guide. Its historical "missing borrow seam" text is superseded by
the actual accepted borrow implementation. Native master/file CAS/merge/delete,
production follow-ups, trusted fresh-process recovery, SQL2008R2 runtime and
real IE resource policy are not solved by a standalone simulator.

Testing order: finish the selected logic/UI, then targeted regression and finite
native scenarios. Shared SQL/archive mutations stay serial despite Local/RDP
guard isolation. No schema changes, reseeding or automatic full-size cache.

## Local output checkpoint (current working branch)

The real main menu now opens a local image-folder output window. Portable model
captures explicit file order, selected rows, inclusive page ranges, TIFF/PDF,
colour, annotation policy, requested names and reason. The technical owner imports
private sealed snapshots, prepares with the actual existing native worker, uses
the published finished-handle bridge, freshly reviews source seals and publishes
through the existing local NTFS CopyName adapter. It does not modify originals,
grant archive or other transport rights, persist settings or fabricate audit.

Per-item receipts survive partial results; unresolved cleanup/Unknown blocks new
submissions. Explicit recovery adds separate observations without rewriting the
original receipt or replaying publication. Actual window close follows resource
drain; parent shutdown refuses to abandon a quarantined child owner.

Release WPF build including real helper projects: 0 warnings/errors. Eight new
focused tests passed, including actual TIFF/PDF subset reopen, collision/source
hash preservation, native cleanup fault/recovery, forged archive/source-version
refusal and portable review/no-replay/invalid-page/close retry. First test failure
was a fixture glob `.tif` instead of planner's `.Tiff`; corrected collision setup
now explicitly verifies `_copy_` output. Evidence: private TEMP
`docview-b-b13-b14-tests/local-output.trx` and `cleanup-first-failure.trx`.

Real main-menu GUI passed under Local stand lease and independent retained-job
supervisor: reason refusal, one collision copy, original/foreign target unchanged,
actual child close, native main exit 0, whole owned tree absent and stand reusable.
Evidence: private TEMP `docview-b-local-output-bb99c4bf640d43e888a6e29a8e402e86`.
Earlier harness failures retained: WPF exposes the same menu peer by two tree
routes (identical RuntimeId), then filename combo/edit share ID1148. Harness now
deduplicates only identical menu RuntimeIds and uses the exact Edit/Button type.
No application selector/guard or success threshold was relaxed. Receipt captions
and enum choices subsequently localized; integration GUI will cover final build.

Remaining: native archive fresh full facts plus real audit/mark, source-backed
settings activation (legacy UseParametersToSave=false), full merge/delete master
contract, A consumer wiring, broader B13 scoped proof and final integration report.
This checkpoint does not close B13.01/B13.02/B14.01 or assert production parity.
