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
