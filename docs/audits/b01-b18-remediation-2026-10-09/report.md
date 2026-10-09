# B01–B18 remediation — working checkpoints

Task B-B01-B18-REMEDIATE-01 (`84e57208b21db48de9a852f0d91bf5bf59939c67`) is **IN_PROGRESS**, not final acceptance. The accepted audit at `e3bfce70ab8c48a91ce42d3784cf5acfb919ba3d` remains immutable. R04a is the first implementation checkpoint; R01–R09 continue in the prescribed order.

## R04a / BGA-017

Implementation commit `b49acf19c5541a1eb195d1ca48516b4c11235857`, tree `5f9353d3fa16bd41738bdcd856098391a6d7a43c`.

Native Save no longer enumerates Type/Person/Storage catalogs before opening. New, Rendition, Acquisition, Fax and UDC consumers share the existing paged type/person and lazy storage chooser contracts. Display reads resolve the captured selected type and at most100 visible person names; unresolved and nonvisible selected identities remain explicit. No first directory row is silently chosen. A remembered template still supplies its original selected type/persons.

The source baseline is `Kesco.Lib.Win.Document/Dialogs/AddDBDocDialog.cs` constructor, lines165–191 at legacy `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`: template IDs are restored through original name resolution, not an arbitrary first type. This restores that behavior; no new behavioral DIV is introduced. Fixed1024 arrays/refusal are removed rather than raised or truncated. UI events operate only on detached input; authoritative save admission remains unchanged.

WPF Save owns its picker cancellation and awaits actual child closure before closing its own HWND. Failed cleanup retains the child owner for a subsequent observed close. Late initial name resolution cannot overwrite a newer type/person selection. Existing simulator arrays retain their explicit provenance checks.

Validation: managed WPF build0 warnings/0 errors;42 focused lookup/storage/save-directory tests passed, no skips. Six new tests cover1500 entries, selected IDs1498/1499, eleventh page/search, missing ID9999,100-name observation limit, storage route offset1400, cancellation/drain. Another17 existing acquisition/fax/UDC composition/recovery checks passed,0 failed/0 skipped (2m42s); these are synthetic actual-worker regressions, not native SQL evidence.

Actual HWND proof `Invoke-SaveDirectoryProof.ps1` opens the real native-shaped Save window with explicitly synthetic ports and performs8 assertions: selected IDs after1024, owned type/person/storage selection, cancel without mutation, parent close while child open. No native SQL/save/delivery was invoked. Receipt SHA256 `C766851BEED43D7D01E094726AE71D49F4963349A7EA121A91DCE64CE99AB396`; WPF assembly SHA256 `34B7DD519356F7E050E84E74413C634975D53083DF22A3C3EE0D956806647441`. All4 invocation processes in Session3 exited, own windows0, unique Local mutex returned. Private first screenshot/receipt retained; final screenshot explicitly waits a Render observation before capture. This is not native SQL or full-route runtime acceptance.

Private evidence: `%TEMP%\DocView-R04a-ba7e6fa8bed1444eaa353b508cabe033`; first run `%TEMP%\DocView-R04a-4f6db25b0a1c43e38e84dbf150518987`. These contain only owned synthetic fixtures. Logs/screenshots are not added to Git.

## Preserved boundaries

No SQL text, schema, procedures, grants, registry, worker/bootstrap/configuration, shared Controls or Guard edits. The existing original lookup/name/tree methods are reused; directory picking makes no write. Cache OFF/schema checks OFF. Protected `DocumentEditingHostService.cs` remains blob `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. User `experiments/` remains untracked and untouched. External EWS/device/fax/renderer/native destructive gates are not implicitly closed by this checkpoint.
