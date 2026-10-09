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

## R01 / BGA-001 checkpoint

Implementation `1ad5d31b2803deedbd8bdadb3c28732246b71101`, tree `29a6e62745c65b9c3c7c9cb38533acabd8cfff46`. **PARTIAL**, with connected portable command processing and remaining consumers tracked independently.

Closed typed commands cover every active HideForm.ProcessXML name plus text ID/i/p, DocView URI, file prefix and multiple XML fragments. Bounded parser prohibits DTD/external entities and performs no IO/SQL/send. Image identity overrides a supplied document identity through the original vwИзображенияДокументов read; omitted/default-image and one-based page semantics remain distinct. Search attributes become the original Options schema; parser-time SQL normalization is delegated to the existing search analysis/execution owner. Unconnected downstream consumers explicitly refuse rather than silently succeed. Legacy SendDoc is an original active no-op, not an EWS action.

DIV-200 was recorded before changing routing. Native owner pipe is authenticated with kernel-reported peer process token User SID and SessionId, scoped also to deployment root. There is no shared agent lock. Initial readiness, bounded queue/history, request fingerprint, two-minute expiry, duplicate rejection, shutdown/drain and unknown/no automatic replay are explicit. Existing UDC durable callbacks bypass ordinary launch routing; existing DocumentSessionRegistry and dirty guards remain the actual UI owners.

73 focused tests passed, 0 failures/skips, including existing startup/workspace/viewer regressions. WPF build: 0 warnings/errors. Actual Windows parent/child transport proof performs10 assertions: queued before readiness, exactly one captured image/page execution, duplicate refusal, second route owner refusal, concurrent independent deployment, oversized packet disconnect, actual kernel peer validation and wrong expected SID/session refusal, healthy channel after malformed input, shutdown refusal/drain. These are transport tests with a synthetic consumer, not native SQL/UI or external callback acceptance.

The first actual transport run found acknowledgment loss when Disconnect discarded unread bytes. It is retained at `%TEMP%\DocView-R01-a734bc1d55254019b2f50042f34dc1c1`; server now observes client closure after receipt delivery under the same finite deadline, with no retry. Final proof `%TEMP%\DocView-R01-984293833a1440c9a03cdf2815382d74`, receipt SHA256 `38964B9FDC7F7DC47FC9B7C4B9BE0AE2101FA95415BB1EF7898BDA9F8FEC6B2F`, Infrastructure assembly `EB62A4B2DD358997CD3D4398773C11DC61AC85F452143901A13D03901AD32416`. Five actual client processes exited; owned supervisor confirms all observed processes exited, unique Local mutex returned. No SQL or sending effects.

Remaining consumers: message R02, external file R07, print/eform R08; source callback response and replicate/tray/console capabilities still require their narrow integration. Native read-only requested-page HWND acceptance remains outstanding. This checkpoint does not close BGA-001 or the whole remediation task.

## Preserved boundaries

R04a changes no SQL text; R01 adds only the original image-to-document read against vwИзображенияДокументов (DocImageDALC original tableName/idField). No new column writes, schema, procedures, grants, registry, worker/bootstrap/configuration, shared Controls or Guard edits. Existing lookup/name/tree methods are reused; directory picking makes no write. Cache OFF/schema checks OFF. Protected `DocumentEditingHostService.cs` remains blob `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. User `experiments/` remains untracked and untouched. External EWS/device/fax/renderer/native destructive gates are not implicitly closed by these checkpoints.
