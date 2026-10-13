# B PREMERGE-CORRECTIONS-58 — source handoff

## Followup after coordinator review 746e94d4

**Followup status: B_SOURCE_READY_FOR_A_FINAL_COMBINED_VALIDATION.** Final B source/helper **`6722a1f8c394a38494937ad2d526c72dccef6e4f`**, tree `d76d01cb3444671aa09fd4e4917dadea7852ce95`; frozen A **`1a9b5379d9f8507a2cdad4fc77ac99084079fa68`**. This supersedes the missing workflow/icon handoff gates in the earlier report below; it does not claim A's final integration acceptance.

Added execution-local routes to both previously missed workflow VMs. Initial types/contracts and pagination use List; child contract discovery/validation stays over the chooser and switches to Browser on Show/Clear. New-form preparation uses Browser. Recheck uses List before acceptance and Browser for an already accepted editor. Existing editor Open/Observe/Recheck use Browser; nested preview content retains its own Content route. Both owned shutdown paths drain commands before Browser Clear. No SQL call count, retry, deadline or public workflow contract changed.

Six new WorkflowPanel58 regressions plus selected existing handoff/URL/producer tests: **40 passed, 0 failed, 0 skipped**, Managed. Covered initial read, pagination, new/sole-child/explicit-multiple-child preparation, recheck before/after acceptance, Observe, nested content override, error/unbound isolation, unrelated caller restoration, cancellation-ignoring late cleanup, and a second owner's concurrent operation. These VMs use direct AsyncUiCommand execution rather than a channel; no fictitious enqueue boundary was added. This followup did not rerun the accepted178 cases or a full corpus/backend benchmark.

Native icon hooks implemented for Chromium owner and MSHTML owner/top-level popup. A's exact original ICO is linked/embedded through [the supplied csproj patch](../../handoffs/agent-b-58/browser-icon-projects.patch), applied **only in the temporary validation checkout**, not to the shared projects in B's branch. Logical name is DocView.Browser.Icon per browser assembly; ApplicationIcon uses the same original file. Multi-frame original is retained; no generated single-frame asset. WinForms TopLevel=false needs explicit WM_SETICON after HWND creation: the initial check failed because icon handles were absent, and the final fix retains separate small/big handles until HWND disposal. Actual final MSHTML checks **NativeOwnerArchiveIcon58 / NativePopupArchiveIcon58 both PASS**. Existing forms native regressions remain PASS. Input remains owned posted messages, not hardware; synthetic SignalR protocol and production UNKNOWN limitations remain.

**Chromium host build PASS** with final icon resource patch. **Chromium runtime NOT_RUN**; its existing popup policy denies independent popup windows. Final overall standalone workflow main/child wait/UI validation is A-owned and NOT_RUN by B, per the followup assignment; the MSHTML fixture tests native icons, not production standalone workflow registrations.

Exact provenance is in [followup-overlay-manifest.json](followup-overlay-manifest.json). Temporary root `C:\docView_migration\b58-followup-a3f26e01`; checkout Git HEAD a3f26e01. Forty tests used combined tree `695082d7a885d9cab35fbdd273bed2ef182923f1` / B a3f26e0118ae91bbf194548d0c9066e7e977c89b. Final native/build combined tree **`100ade5544e8ae17be807654dab9f9a72f4ab4e1`** uses the recorded later B native overlays and own helper at6722a1f8; A exact src/tests overlays and the explicit browser-project patch are separate. Runtime SourceVersion a3f26e01 does not identify these overlays. Neither run is clean own HEAD validation; no A product files were committed into B's branch.

Receipts: [followup-test-receipts.json](followup-test-receipts.json), [followup-native-proof.json](followup-native-proof.json), [followup-release.json](followup-release.json), [followup-cleanup.json](followup-cleanup.json). Local raw files: `C:\docView_migration\artifacts\B58-WorkflowFollowup\tests.txt`, `cef-build.txt`; native final evidence `C:\docView_migration\artifacts\B58-WorkflowIcons-Final`. Focused test compilation had existing XML/platform/analyzer warnings; proof and Chromium builds completed with zero warnings/errors at the requested warning level.

Remaining handoff: **A applies the supplied project patch and runs final immutable combined validation**, including actual standalone initial List SQL / prepare / Browser loaded/release, stamp routing, child/picker and dirty-owner behavior. No additional B Core/native implementation remains from the followup. Original production SignalR incident, real forms, baseline XObject writer defect and cold PDF acceleration retain their prior backlog/deferred status. No distribution or integration merge was made.

Final owned main/native processes exited; no process remains under either own followup GUI evidence root. **STAND_RELEASED**. Temporary exact source/evidence retained for review. Untracked experiments and protected editing host preserved. After publishing this followup, stop for coordinator review.

---

## Earlier B58 report — accepted scoped, preserved evidence

Status: **B_SOURCE_READY_FOR_A_COMBINED_VALIDATION**. R58-02 producer routing and exact display loading are implemented; R58-03 document fragment adapter/native regressions pass. This is not overall premerge acceptance: A-owned display registration, stamp UI integration and final combined validation remain gates.

## Exact source and evidence

- Assignment: coordinator `a34c5d2f7e32c4e9e39734dda7595630b994b593`.
- B source/helper handoff: `afa4c159228096f14d40678bca0d00320ac85a8b`, tree `9fb66dafebe26a6d2657809b6812703faf0b262e`.
- B product snapshot used by final tests: `4698064e7a52a43cf7596370f6cb0eb637e756f1`, tree `9df82cb13f5b8c159cc68d2b7542ad817a2b6e4a`. Later B commits change only the proof helper.
- Frozen A API/product overlay: `6ffa3a690ddbf732ac990e708754bde75e74577f`.
- Temporary combined checkout: `C:\docView_migration\b58-v-cfccebdc`, Git HEAD `cfccebdc81b246d779ac2ac3446f21f1baf22aec`, explicitly staged combined source tree **`8472cc2d9943fafd89b145cef2fe6662d0d82d47`**. A exact src/tests blobs and B later test/session/annotation overlays are listed in [overlay-manifest.json](overlay-manifest.json); helper blobs come from the own B checkout at afa4c159, not the temporary checkout's older tools.
- The runtime assembly SourceVersion reports cfccebdc. It does not identify the combined overlays; the manifest/tree is authoritative. These runs are **not validation of clean own HEAD**. B uses A's additive API and requires the counterpart integration to build. No A product files were committed to B's branch.

## Implemented

R58-02: actual preview content/full-page/detail/overlay delegates use the bound PreviewViewModel Content role; viewport thumbnail consumers use their own Thumbnails identity. Editor rendering/detail/annotation work uses the editor VM Content role, and its nested thumbnail consumer uses the owner VM Thumbnails role. Signature load/add/remove uses the signature VM Signatures role. Electronic form Resolve/Show uses its preview Browser binding inside the serial consumer.

The editor's independently running channel actor now captures the admitted panel GUID per Pending and restores it during execution. Its background lifetime and unbound requests clear inherited routing. This fixes the extra queue boundary where an AsyncLocal route in the UI caller alone could not reach the operation. No protected editing host or public DTO was changed.

ElectronicFormDisplay uses `EnterPanelLoadingAsync` for the exact registered ContentControl, with no global fallback. The preview's frozen A registration supports this. The separately owned ElectronicFormWorkflowWindow is **not registered in A6ffa** and must receive A's task58 registration/lifetime patch before its route is ready. [Exact handoff](../../handoffs/agent-b-58/producers-browser.md) names every producer identity and the required owner lifecycle. B's fixture registration does not close this product gate.

R58-03: EngineForDocument no longer rejects an otherwise allowed fragment. The existing policy-to-engine-to-native path preserves legacy string construction for main/separate forms. Fragment parameters remain in the fragment and are absent from HTTP GET. HTTP/HTTPS, user-info rejection, document URI limit and origin policy are retained; selector fragment restrictions are unchanged.

## Validation

| Check | Result | Scope |
| --- | --- | --- |
| Focused producer, URL, queue/context tests and related existing regressions, Managed | PASS, 178/178; 0 failed/skipped | Final combined source tree above |
| Same focused tests, Native TIFF | PASS, 178/178; 0 failed/skipped | Same combined source tree |
| Native MSHTML controlled delayed main response | PASS | Browser waits before Loaded; second registered panel stays idle; browser wait releases after Loaded |
| Eight native initial GET cases | PASS | Four templates normal/query/fragment/query+fragment × main/separate; actual received query equals expected; fragment absent from request |
| Two registered visible panels during idle SignalR | PASS | SQL wait in List panel does not wait Browser; ws and poll |
| Existing form button/keyboard/link/POST/popup opener/script close/script error/404/SignalR checks | PASS | Own loopback native fixture |
| Full corpus/five-run benchmark/SQL writes/domain endpoints | NOT_RUN | Not requested for corrections58 |

`PanelProducer58Tests` covers producer identity after queue creation, inherited caller route isolation, cancellation-ignoring late provider cleanup, editor actor sequential bound/unbound work, actual form consumer identity, and engine routing for both engines. Focused regression filter also includes DatabasePanel57, PreviewNavigation57, SignatureOverlayRefresh57, ThumbnailWarm57, ElectronicFormUrl57, DocumentEditingSession, InitialPageRead57, ElectronicFormNavigation, Incident48ElectronicForm, DocumentSignatureService, DocumentActionViewModel, DocumentEditorViewModel, PreviewDetail and ThumbnailSql56.

For the test child shell only, origin enforcement was explicitly enabled for the existing strict-policy tests. The GUI proof retained the product origin-policy default; the fixture reports it rather than changing it. Production defaults are unchanged.

Final GUI invocation:

```powershell
& tools/validation/pdf-navigation-sql-57/Invoke-Proof.ps1 -Backend Managed `
  -SourceRoot C:\docView_migration\b58-v-cfccebdc -Forms -DesktopInput `
  -EvidenceRoot C:\docView_migration\artifacts\B58-NativeForms-Loading
```

Machine-readable GUI evidence: [native-forms-proof.json](native-forms-proof.json). Raw local test receipts: `C:\docView_migration\artifacts\B58-cfccebdc\final-Managed.txt` and `final-Native.txt`; GUI build/stdout/stderr/logs live under the final EvidenceRoot. Build succeeded without warnings/errors. Earlier proof attempts exposed a fixture reflection lookup error, fixed before the final pass; intermediate passes are not substituted for the final source identity.

Native input used owned posted mouse/keyboard messages, **not hardware input**. SignalR fixture is ASP.NET Core JSON; the real legacy deployment/version is unknown. MSHTML SSE/EventSource remains unavailable on this stand. This does not establish the cause or resolution of the real production SignalR incident. Native URL proof ran on the Managed TIFF product configuration; TIFF-independent adapter/unit regressions passed on both backends.

## Remaining exact gates / backlog

1. **A R58-01/integration:** apply unchanged B57 stamp callback handoff to actual main/child/picker/dirty-editor routes; then perform A's scoped combined build/UI checks. B's API signatures did not change and no B-side incompatibility was found in frozen source.
2. **A R58-02 owner registration:** register ElectronicFormWorkflowWindow's exact web container before invoking the display factory; retain registration until pending work and browser cleanup drain. Exercise separate/main/child workflow owners in final integrated validation. No fallback was added to hide a missing registration.
3. **Native icon hook:** resource/exact browser-host csproj handoff from A was not supplied in the frozen source/task. No shared csproj/resource was guessed or copied. Await that exact handoff before claiming this hook complete.
4. Real production forms/SignalR incident remain UNKNOWN; baseline PDF XObject writer failure and further cold-PDF acceleration remain explicit B57 backlog, outside58.

## Cleanup and preservation

[release.json](release.json) confirms the final finite supervisor's owned process exited; [cleanup.json](cleanup.json) confirms no executable remains under any of this task's four owned GUI evidence roots. Foreign processes were not terminated. **STAND_RELEASED** (no shared guard).

The temporary combined checkout and own evidence are retained for exact review, not published as a distribution. Own branch only; integration/main/submodules/tags/shared state were not written. No SQL/registry/ACL mutation, new SQL probes/retries/timeouts, benchmark expansion or publication. Protected DocumentEditingHostService.cs was not read/edited/hashed; untracked experiments were preserved. Cache OFF, Managed default, base-only thumbnails and frozen SQL120/deadline contracts remain unchanged.

Stop after this report for coordinator review as required by corrections58.
