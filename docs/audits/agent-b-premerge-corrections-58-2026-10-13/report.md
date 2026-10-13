# B PREMERGE-CORRECTIONS-58 — source handoff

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
