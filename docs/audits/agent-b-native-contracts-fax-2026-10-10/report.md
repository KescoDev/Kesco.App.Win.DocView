# B-NATIVE-CONTRACTS-FAX-08 — independent package completed

Status: **PACKAGED_FOR_SCOPED_REVIEW**. All B0–B5 blocks and available reserve items are finished within B ownership. This is implementation, source investigation and controlled/local evidence; coordinator acceptance, shared-startup integration and real-domain/device acceptance are separate.

* Branch: `codex/agent-b-native-contracts-fax-2026-10-10`.
* Accepted product: `bd56399b5ae19471bdf5305dbc56835c324471af`, tree `1330ba39e53aeb03f045665851c1f13ae5ec00ed`.
* Common branch source base: `b076a98120c8fceefc8ef4b8b77185e30634d799`; coordinator activation: `46a1f9ee7e34dffcf3b737a18e1a20b6d3e35cd8`.
* **Verified product/package commit: `fcff87e529323bc4e3c7b342a165053275b32054`; tree `3ad8ef4e1ccf13b096ea2bbdd4fc61d8bb5c212e`.** The subsequent report commit changes documentation only and is not another tested product.
* Legacy pin: `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`.

## Completed blocks and reserve

| Block | Finished result | Evidence / exact limit |
| --- | --- | --- |
| B0 | Read-only local definitions, registered COM implementation, original/installed WSC and Kesco_XP source/binary inventory | [inventory](source/inventory.json); no reinstall, DDL, grants, options or archive mutation |
| B1 | Full SQL metadata commit → actual WMI Copy/Delete/Copy → size/time/main → replication/UDP → client chain, separately for ordinary, printed previous and selected remainder | [overwrite decision](../../features/native-contracts-fax-8h/overwrite-contract.md). New evidence proves delete/copy and post-commit gaps; **DECISION_REQUIRED**, ADR0007 guard unchanged |
| B2 | Provider-neutral recipient contracts/service/latest-operation view; original DS_person view/type/person joins, bounded Unicode literal search/page and exact actor/contact/person revalidation; optional original DS_user dial conversion; actual owned chooser | [source map](../../features/native-contracts-fax-8h/recipient-source-contract.md), new reader tests and local SQL read. No guessed contact CRUD or alternate connection resolver |
| B3 | Additive NativeFaxDesktop/FaxFeatureFactory hooks; immutable directory destination captured by existing fax workflow, revalidated before preparation and dispatch; independent Send rights and existing held-source/journal ownership | [exact handoff](../../handoffs/agent-b-native-contracts-fax/integration.md). CONNECTED on controlled ports and own factories; shared startup **IMPLEMENTED_NOT_WIRED**, real telephony disabled |
| B4 | Protected pre-dispatch refusal retained for reopened native mutation/image deletion; image outcome reaches actual service/recovery view; exact mismatches rejected, post-dispatch Unknown remains fenced | [source review](../../features/native-contracts-fax-8h/source-review.md), first failure and final regressions. No deletion replay or success inferred from absence |
| B5 | Final affected build, targeted 80-test run, actual fax/recipient HWND proof, local SQL reader proof, exact binary hashes and finite owned cleanup | Final receipts below; controlled sender is not physical delivery or native server-write acceptance |
| Reserve 1 | Exact native InsUpd/copy/merge/image-delete/eform-delete field/parameter/order comparison against available sources | [review](../../features/native-contracts-fax-8h/source-review.md); no new causal discrepancy found; no server changes |
| Reserve 2 | Legacy PrintUrl/orientation/default credentials/MSHTML template assets and renderer choices | [HTML decision](../../features/native-contracts-fax-8h/html-print-decision.md); IE POC remains disabled, missing approved contract/assets identified |
| Reserve 3–4 | Fax independent Save/mail/send/Unknown/keyboard/pending close; retained mixed/partial journal states and recovery messages | Final GUI and affected native/fax tests; actual image refusal propagation gap fixed, no new prepared source/worker left held |
| Reserve 5 | Decision-ready overwrite options: retain refusal (recommended), explicitly approve legacy-equivalent risks, or separate server/file project | Three separate operations and failure inventories supplied; no autonomous ADR weakening |

NativeDocumentSaveCompletion fresh authorization and durable uncertain-group fence were source-reviewed and checked by focused existing regressions. Eform print preparation/Report2005/EMF worker limits, capture, geometry and cleanup were reviewed; no new defect established and their APIs/source were unchanged, so the old renderer matrix was not repeated. Post-save typed committed receipt routing was reviewed without editing A-owned consumers.

## Verification of this product

* Final affected build: `FaxProof/DocView.FaxRecipient.Proof.csproj`, .NET SDK 10.0.401 / runtime 10.0.12, `--no-restore --disable-build-servers -m:1 -nr:false -p:UseSharedCompilation=false -p:DocViewSkipPublishedWorkers=true`. **0 errors**; one existing A-owned CS4014 in MainWindow.MessageNotifications.cs:73. It was not changed.
* [Final targeted test receipt](tests/final-product-complete.xml): **80 passed, 0 failed, 0 skipped**. Includes FaxRecipient, native deletion/mutation, fax workflow/desktop/sender contracts, image workflow and the two relevant completion fence regressions. No full suite/benchmark. The earlier 62-test receipt is superseded; the intermediate 28-test consumer proof is retained separately and not added to the final count.
* [Final actual WPF proof](gui/final-complete/fax-recipient.json): **17 checks passed**, four recorded DS_person reader calls, one controlled sender invocation returning Unknown, zero external send/database writes/physical print, zero remaining owned windows. Uses the existing factory/workflow, actual recipient/fax HWNDs, synthetic directory rows and real private FileDeliveryAttemptStore. Routed Enter/default/cancel metadata are tested; no global keyboard injection or full visual/accessibility audit is claimed.
* [Supervisor](gui/final-complete/supervisor.json): Success=true, SharedLock=false, MutexReturned=true, OwnExitProven=true; both owned PID/starttime/session captures exited. Final independent process check found **0** remaining DocView/testhost processes under this checkout. **STAND_RELEASED** refers only to this invocation.
* [Local SQL proof](local-sql/local-person-readonly.json): actual localhost DS_person reader, current administrator SID mapped independently via inventory, literal synthetic prefix plus nonexistent exact synthetic identity; PASS, no writes/real directory values exported. This is not ordinary-operator, SQL2008R2 or real-domain acceptance.
* [Final binary hashes](binary-hashes.json): WPF SHA256 **65C7244665B8F934100206FFDE70A6255A302CA0CD7DBF9D96E4407C8638A10E** agrees with the final GUI receipt. Application/Domain/Core/Infrastructure/Persistence DLL hashes also agree between the final portable test output and actual GUI output. Other intermediate GUI directories were built from earlier source and are retained only as superseded diagnostics.

Regression covers bounded/page/Unicode/NULL/composite linked identities, permission/same-SID actor admission, stale/deleted contact, cancellation-ignoring late provider, explicit confirmation/cancel, final revocation before sender, Unknown/no-redial, missing native Send authority without disabling Save/mail, and old seven-field durable send fingerprint compatibility. Image recovery exercises the real service and view, zero new Check/Delete on Aborted recovery, wrong actor/operation/document/image, retained DispatchIntent uncertainty and no replay. Existing actual journal-worker mixed-kind recovery is included.

## First failures and causal fixes

| Failure | Cause | Fix and final verification |
| --- | --- | --- |
| [First native regressions](tests/first-failure.xml) | Durable Aborted was reopened as Unknown | Preserve exact protected AbortIssue; known historical refusal for old envelopes; final native regressions pass |
| Image actual recovery source reproducer | Receipt-only boundary returned null for Aborted → service Unknown → view unconfirmed | Optional exact outcome reader, backward-compatible receipt fallback, explicit refusal UI; actual service/view regressions pass |
| [First real HWND cancel](gui/first/fax-recipient.json) | Idle async disposal completed synchronously inside OnClosing and attempted recursive Close | Dispatcher final close after drain; actual cancel and pending-read close now pass |
| [First local SQL read](local-sql/first-failure.json) | Legacy base-field Name was incorrectly assumed to be Кличка on vwКонтактыЛица | Actual view has no Кличка and has linked-person UNION; provider joins original vwЛица and captures composite contact/person. Final actual SQL reads pass; server lookup/schema unchanged |
| Inventory helper first parse | PowerShell 5.1 interpreted non-BOM UTF8 Cyrillic incorrectly | Helper saved with UTF8 BOM; source inventory completed. This was a harness encoding failure |

## Remaining prerequisites — per capability

| Capability | Status at handoff | Exact next requirement |
| --- | --- | --- |
| Read-only fax contact choice | CONNECTED in B factories / IMPLEMENTED_NOT_WIRED in main composition | A supplies independently resolved diagnosed DS_person and optional original DS_user conversion; exact optional signatures/lifetimes provided |
| Shared EN/ET new captions | OWNER_HANDOFF | [Exact RU→EN/ET JSON](../../handoffs/agent-b-native-contracts-fax/fax-recipient-captions.json) for existing catalog. Until imported, missing keys use normal Russian fallback; no second engine |
| Native fax dispatch | EXTERNAL_GATE / USER_DEFERRED | Actual original held-source/audit/preparation, separate Send rights, approved server/destination and response/status correlation. Default SqlLegacyFaxSender remains disabled; only explicit simulator preparation exists on accepted baseline and is not injected into native mode |
| Directory create/update | EXTERNAL_GATE | Active external ContactDialog/editor and exact original persistence authority/contract. Read-only selection is implemented; no invented CRUD |
| Ordinary / previous printed / selected remainder overwrite | DECISION_REQUIRED | Separate acceptance of each flow's full partial/file/concurrent-writer semantics; ADR0007 stays enforced |
| HTML print-template renderer | DECISION_REQUIRED / MISSING_SPECIFIC_SOURCE / EXTERNAL_GATE | Original print-template assets, approved origins/auth/layout/orientation and renderer choice. No print parity or IE POC activation |
| Ordinary operator, SQL2008R2, Report/EWS/device/fax/browser endpoints, RC publication | USER_DEFERRED | User explicitly assigned later testing to the actual test domain/equipment. No stand escalation or physical dispatch attempted |

These gates do not leave independent B source implementation waiting on A. [Coordinator proposals](../../proposals/agent-b-native-contracts-fax/capability-status.md) are separate from canonical state/ownership/CSV/DIV registries, which B did not edit.

## Preservation and limits

Program/MainWindow/DocumentWindow/FeatureEntryPoints/shared settings/logging/localization/DataAccess, legacy/submodules/main/integration/tags are unchanged. No moving A ref imported. Protected DocumentEditingHostService.cs remains Git blob `abf9a00dd0f61be53ee2f8530d805368d6b83e76`; original untracked `experiments/` preserved. Cache and schema-column checks remain OFF. Independent DS_user/DS_doc/DS_person/DS_buh resolution is consumed, not duplicated; no DS_buh retry.

SQL inventory is read-only. Definitions with authentication-assignment markers are hash-only, not exported; exported SQL secret-assignment scan found zero matches. Registered installed WSC is hashed, not copied into this report. Captured GUI directory data is synthetic. No physical fax/mail/print, real archive overwrite, SQL mutation, credentials disclosure or production acceptance is claimed.
