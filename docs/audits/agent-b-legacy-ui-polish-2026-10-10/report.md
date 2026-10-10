# B-LEGACY-UI-POLISH-09 — completed visual package, scoped handoff

**COMPLETED_SCOPED_WITH_HANDOFFS_AND_VALIDATION_GATES.** Исправлен визуальный слой38 разрешённых product paths: Save/rendition/recovery/archive/completion/subset/copy/deletion, editor annotations/output/draft, Mail/Print/Scanner/Incoming, settings/news/callback/external/found/electronic-form/web dialogs. Кнопки получили source-derived размеры/отступы, сохранили системный WPF template и исходные команды; устранены растягивание Save footer и обрезание длинных подписей настроек. Ни один функциональный finding не скрыт под общим PASS.

## Exact source and ownership

- Branch `codex/agent-b-legacy-ui-polish-2026-10-10`, assignment35 / baseline **2da3bcfaf523a4a2d0164d3039e7df5c953b3161**.
- Product **0dd9fa36b71df3cb628194d97d25322b6ac6f60c**, full tree **bf2c4deefff715a2a50445cfe7981ead823c7da8**;23 core invocations recorded this exact clean HEAD with no dirty src files.
- Tool extension **3726565f61a1e372ec1de5bedcd458ce96e936cf** adds actual viewer/thumbnail proof and validates the remainder review fixture. Its `src` tree and product0dd9fa3 `src` tree are identical: **6d8d6ad50377aa765bf3ca74a7204996f107adcf**. Four supplemental successful invocations and web/DPI failures use this tool pin. Their loaded binaries are recorded separately; no claim that informational-version bytes are identical across rebuilds.
- Core loaded assemblies checked by Name/Sha256: every observed assembly has exactly one hash across23 invocations. Manifest file hashes themselves vary with lazy-loaded assembly sets/order, so they are not used as a binary-equality claim.
-147 existing owned product paths are covered by514 inventory rows, with declared classes/records/enums, assets/data, actual scenarios or precise source-only status.38 product paths changed. All other product/logic files read-only; no moving A import, merge, integration/main/submodule/tag or fax changes.
- Protected DocumentEditingHostService.cs blob **abf9a00dd0f61be53ee2f8530d805368d6b83e76** unchanged; source never read. Original untracked `experiments/` preserved. Runtime reflection reads existing isolated fixture ports / public contract metadata, never mutates private VM fields.

## Verification and actual limits

| Check | Result |
| --- | --- |
| Affected probe/WPF build | PASS,0 errors; clean product build emitted5 existing test-project analyzer warnings: CA1416 RegistryValueKind.String/ExpandString (LegacyDatabaseConfigurationTests92/93), xUnit2031 (SqlProducerDiagnosticTests70/71/72). Incremental builds also passed. No full suite/benchmark/fax tests |
|105 existing C# visual contract audit | PASS: handler/lambda/constructor/default/cancel/Command/CommandParameter/SetBinding token contracts preserved; only explicit visual wrappers normalized |
| Core actual WPF matrix |23 scenario-group invocations completed: RU13 groups, EN5, ET5. Supervisor Success/ActualExit/MutexReturned true for all; no forced cleanup in these final invocations |
| Supplemental actual WPF |4 completed: valid remainder review/extras RU/EN/ET and DocumentWindow/content/thumbnail viewer RU; same product src tree, separately pinned tool/binaries |
| Native screenshots |426 final-success HWND client PNG captures;267 personally reviewed. Remaining159 are explicitly capture-only, predominantly unchanged source families or superseded same-template extras captures; not visual PASS.278 earlier/web-failure native captures,152 reviewed. Raw PNG outside Git; manifests contain hashes and explicit reviewed flags |
| Keyboard/UIA |255 result rows:112 native-input audit records,134 foreground-blocked WPF/UIA fallback records,9 native Combo Escape failures. These counts are records/scenarios, not255 passing tests. Screen-reader proof is false.71 rows observe empty tab-stop peer names;108 observe absent label associations. Absence of LabeledBy alone is not a confirmed accessibility violation where a meaningful Name exists |
| BGA020/S04 |Three real HWND maximize/restore/minimize cycles preserve max and restored bounds; final minimum capture available. Defect not reproduced at native96; no speculative geometry change |
| Pointer states |Representative OperatorLanguage Cancel actual native hover/pressed captured; disabled/default/focus observed in dialogs. System template retained. Not every button/theme/high-contrast state was separately tested |
| Native DPI |96 measured, awareness1, work area1920×1032.120/144/192 preflights precisely BLOCKED_ENV(actual96). Raster125/150/200 supplemental only |
| Web selector cleanup |Confirmed product failure, exit-532462766; actual process exited, mutex returned, no forced cleanup. Style before/after available; runtime lifecycle NOT PASS |
| Final source hygiene |Affected formatting and git diff --check passed; paths within whitelist/support roots; source-contract source unchanged after proof |

Commands from repository root:

```powershell
dotnet build tools/validation/legacy-ui-polish-09/Probe/DocView.LegacyUiPolish.Probe.csproj -c Release --no-restore --disable-build-servers -m:1 -nr:false -p:UseSharedCompilation=false -p:DocViewSkipPublishedWorkers=true -v:quiet
dotnet run --project tools/validation/ui-unification/Contracts/DocView.UiUnification.Contracts.csproj -c Release --no-restore -- C:\docView_migration\docview_2nd_agent 2da3bcfaf523a4a2d0164d3039e7df5c953b3161 "$env:TEMP/DocView-Polish09-contracts.json" docs/tasks/non-fax-logic-ui-ownership-2026-10-10.json
& tools/validation/legacy-ui-polish-09/Invoke-PolishProof.ps1 -Mode save -Phase after -Language ru
& tools/validation/legacy-ui-polish-09/Invoke-PolishProof.ps1 -Mode extras -Phase after -Language et
& tools/validation/legacy-ui-polish-09/Invoke-PolishProof.ps1 -Mode priority -ExpectedDpi 144
& tools/validation/legacy-ui-polish-09/Export-Evidence.ps1
```

The DPI command intentionally refuses on this96DPI monitor; rerun on an independently configured144DPI context. Final published docs/support scripts do not change the pinned product src tree. The105-file audit covers source contracts, not business behavior or functional acceptance. Source constants alone were not used to close visual findings: target before/after windows were personally inspected.

## Evidence and findings

[Inventory](../../ui-parity/legacy-polish-09/inventory.csv), [visual findings](../../ui-parity/legacy-polish-09/findings.md), [legacy reference](../../ui-parity/legacy-polish-09/legacy-reference.md), [review index](../../ui-parity/legacy-polish-09/review-index.md), keyboard-accessibility.csv, dpi-matrix.csv, image manifests and runtime-scenes.csv contain exact per-scenario qualification. [A handoff](../../handoffs/legacy-ui-polish-09/agent-a-findings.md) includes exact source blobs, reproductions and two apply-check-validated but unapplied patches.

Remaining gates are explicit:

1. **H01 A print chooser**: real unsupported chooser inspected; minimal Dialog/three-button patch prepared for A-owned physical file. No concurrent edit.
2. **H02 behavior**: Escape closes Save/rendition/annotation/groups/editor/print chooser with an open ComboBox; nine RU scenarios. Existing handlers preserved; A must correct popup-aware cancellation and test child focus return.
3. **H03 behavior**: WebSelectionWindow synchronous disposal reenters Closing; queued-close patch proposed, not applied/tested as a fix.
4. **H04 lifecycle seam**: DocumentSaveStandWindow auto-init uses fixed shared simulator roots and fax composition; no safe owned read-only root launch. Individual real Save forms are covered instead.
5. **H05 validation**: native125/150/200%, EN/ET native foreground, full screen-reader/accessibility acceptance, remaining unmarked body/status/action localization. Explicit metadata gaps and source-only/capture-only inventory rows remain; no assertion that every declared helper or every possible state was runtime accepted.
6. **USER_DEFERRED**: actual domain/EWS, printer/scanner/drivers, renderer/native SQL side effects remain independent later acceptance. Fax fully paused. No SQL/save/send/print/delete/signature operation invoked during visual proof; no DS resolution/cache/schema/SQL-server behavior changed.

Legacy **SOURCE_REFERENCE** at cda8bc4eb27e7c72189ed40781b1d10cbebf1537, runtime **NOT_RUN**. Later early-before runs are staged, not all clean-baseline binaries. No old report PASS is imported as current acceptance.38-path fixes do not redesign classic compact/icon controls,25/75 split, routes or existing artwork.

## First failures and owned cleanup

Earlier fixture failures are retained separately: missing nonpublic/optional constructors, Mail Cancel selected instead of window Close, missing real annotation read command, and refusal proxy throwing during DisposeAsync. Only the isolated probe/support seams were corrected. The failing LocalOutput fixture run `before-save-ccc2a87995394f4cbe78d920ed4607f3` reached the finite supervisor deadline and forced cleanup **of its own Job**; ActualExit and invocation release were confirmed. It is not reported as a normal exit. Initial native Escape failure was changed from aborting the matrix to a recorded per-case failure, not suppressed into PASS. Remainder fixture initially had an inconsistent NewImage request; tool3726565 uses the real prepared-remainder baseline/ReplaceImage graph and validates it before display. Web fatal Closing failures remain product findings.

Every final run owns unique invocation/TEMP, Local mutex and PID/starttime/session/descendants. No shared admission or stand queue, no foreign process cleanup. Final27 successful processes were checked against exact recorded PID/start/session and are gone. Web/DPI receipts also confirm actual exit/mutex return. **STAND_RELEASED** refers only to these owned invocations, not another agent's session.

Coordinator merge/review is pending. This package reports completed B visual changes plus concrete handoffs; it does not claim production acceptance, native save correctness, all localization/accessibility gates or zero remaining product defects.
