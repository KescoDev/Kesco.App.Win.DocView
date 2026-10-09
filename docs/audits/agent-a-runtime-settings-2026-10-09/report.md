# A-RUNTIME-SETTINGS-07 — completed available package

**COMPLETE_AVAILABLE_SCOPE / EXTERNAL_AND_INTEGRATION_GATES_REMAIN.** Agent A finished
the independent implementation, targeted regressions and available runtime checks;
no wait for B, moving-ref import, new package publication or B20/production acceptance.

Branch: `codex/agent-a-runtime-settings-2026-10-09`.
Accepted baseline `d67a844b023218a6bd9d3d7fd74603d61facc746`, tree
`03bedd15f022cb20de4cea73b64061bd11fa49fb`; activation completed marker
`410b6e241a2a73076e0e2eb3d80287f08039d137` (coordinator activation df9597c).
Implementation commits: e7cbac5 then **fb320672637bb44211845433a948ff0989b4e42f**,
tested completion tree **f9453b425ee0647de72bfbb9672156369b252b8c**.
The final report commit changes documents only and is not its own tested product pin.

## Findings -> implementation -> checks

| Finding / task | Change | Evidence and limit |
| --- | --- | --- |
| M09E01 / A1 | RuntimeDatabaseRoles; SqlArchiveReader/SqlCatalogStore employees and SqlOperatorLanguageStore Users injection, Documents settings; independent deferred Persons/Accounting | Factory/role/HKCU/env/TLS tests; actual read-only preflight: independent keys from HKCU, Users SID mapping1, Persons SELECT1 true, SQL major16. No accounting connection/workstation discovery/write |
| M09E02 / A2 | Common executor publication across Query/Write/non-atomic/nonquery/bounded/catalog/discovery/workstation; one run session; original failure/Unknown/outputs preserved; additive diagnosed marker excludes SQL outer duplicates | Actual SqlClient connection faults against an owned ephemeral listener; real DS_doc conversion/timeout/background/voluntary cancel, role separation, 0/29/30 clock admission, hidden pending/resume, disabled UI keeps log. Presenter uses an explicitly controlled WPF owner, not a claimed full native startup |
| M09E03 / A3 | Program.Startup explicit async application lifetime, actual first paint, main ContentRendered closes splash, cancellation-aware constructed-window join; existing logger rotation/drain | Exact fb32067 DocView.exe normal/fatal startup, RU/EN/ET/main-child flow; actual early splash cancel; compiled bootstrap join cancellation before Show and during ContentRendered. Actual forwarding process returns before UI/config/SQL to controlled owned resident queue |
| M09E05/06 / A4 | Non-Work LoadSurface uses existing RunContentSelectionAsync with revision/context/close guards |20 workspace cases Work/Catalog/Found/Shared/DocumentNode x both orders x current/cancel; actual main page2/child page1, child page2/thumb/info changes, close, main page3 |
| Observed shared-tree navigation defect | SharedFoldersViewModel clears inactive visual selection and guards rebuilt selection by active-source flag; remembered read context/provider operations retained | Work navigation was cancelled by a shared refresh in the first GUI diagnosis; source regression + exact actual Shared read-only/full-access/owner -> Work -> Catalog proof pass |
| A5 / B19 consumers | Confirmed message/read-delay/GotoNext/EndWork defaults, personal compose/mailing sort including existing native-save follow-up factories, fax initial filters, barcode, saved-query timer, news/printer and search threshold |120 preference cases; detached/changed-fields-only/Unknown reread/profile protection; actual workflow defaults/cancel, fax entry and UDP Notify OFF Apply. Remaining signature/fax-recipient seams explicitly handed off |
| A6 | Captured numeric draft culture; static RU/EN/ET captions/accessibility IDs and existing keyboard bindings retained | Actual RU->EN->ET->RU in owned main/settings, child info below/thumb toggle; named matrix in acceptance-matrix. Native96DPI only; no native150/200/high-contrast claim |
| BGA001 / A7 | Source Search/CheckSimilar choices, original similar RPC reuse, authenticated captured callback HWND/default-credentials HTTP with explicit origin, bounded cancellation/revalidation; tray and async dynamic console | Actual DocView Found editor/search/choice -> numeric1001 WM_COPYDATA reply; independent two-process callback kind1024/birth/SID/session/closed peer refusal; actual forwarding retains image121/page3. No production callback URL invented. PrintDocs/force-replicate source no-ops retained |
| BGA018/019/020 | Targeted shared/catalog readiness, actual cold worker,3 maximize/restore cycles | Exact SharedAccess read/Add-enabled/Close with no grant edit, Work->Catalog and contained grid; cold TIF first-page1792ms, same worker next-page5ms. Small fixture, one cold request, no backend override/deadline increase. Original native failures NOT_REPRODUCED_IN_CONTROLLED_SCOPE |
| A8 | Read-only source preflight/role split, updated domain runbook, historical old/new executable receipt admission | Developer/proof/deployment-probe builds; source-reviewed receipt name/length/runtime checks; no sealed ZIP modified and no new publication. Source/contract handoff below |

[Consumer map](../../features/runtime-settings-completion/consumer-map.md),
[named acceptance/UI matrix](../../features/runtime-settings-completion/acceptance-matrix.md),
[typed integration handoff](../../features/runtime-settings-completion/integration-handoff.md),
[runtime runbook](../../features/runtime-settings-completion/runtime-runbook.md),
[coordinator progress proposal](../../proposals/agent-a-runtime/progress-completion.md).

## Checks and pins

**299 distinct focused test cases passed, 0 failed/skipped** across two non-overlapping
final filters:179 runtime/DB/logging/IPC/shared cases +120 named preference classes.
The first broad filter's `DocView.Tests.Preferences` namespace matched no preference
classes (their namespace is DocView.Tests); the dedicated120-case run explicitly
enumerated the12 class names. Coverage is therefore counted from actual TRX names.
The20 source selection cases include both phases and cancellation, not parser-only tests.
No full suite/stress sweep was run.

The exact committed product was rebuilt with `DocViewSkipPublishedWorkers=true`, no
Publish. ActualEntry, ActualReadiness, ActualError and compiled StartupJoin passed on
that build with normal owned cleanup. Earlier callback/notification/provider/cold
proofs were on the same finalized relevant source before the final bootstrap/shared
selection fixes; their recorded binary hashes/fixture scope are preserved separately
in report.json. They are not relabelled as exact final binary runs. No repeated green
benchmark was performed.

Exact main apphost SHA256:
`DCB165D4CE34F7B539A3A1BFA762C73E165E888FCDD5D97A9C8AA84B295191B9`.
Exact main managed assembly SHA256:
`A902D847103EEAAA6578977BDB5B116C8A9E13A6BBF27D304F5DAF99110CB14C`.
Proof apphost SHA256:
`ECD7C73693C910C6187626AD961677E1F5B74E5D5BC5419F4634129D76B5B2B7`.
Cold-worker tested SHA256:
`802233E79F1F625729FAE24BAD9F069AAA6E02FD18164B865C8CE625B7E75E7B`.
Complete hashes, safe receipts, source/blob manifest and private evidence directory
names are in report.json. Raw provider logs/connection values/SID/document content
remain outside Git.

The exact Release build reports one CS4014 warning for the guarded deferred notice
Dispatcher callback; no error. The callback tests closing before opening any notice;
owned main/service/queue drain checks passed. Tests also retain pre-existing platform
analyzer warnings. These are not hidden or called test failures.

## First failures and disposition

- Initial actual-entry popup vanished during UIA lookup; safe owned ID inspection was
  added. Earlier proof cleanup with expanded combos blocked UIA.Close and needed the
  outer120s owned supervisor. Final failure cleanup posts close only to owned HWNDs.
- Language choice items expose a TextBlock peer, not a direct SelectionItemPattern.
  The proof walks bounded owned ancestors; no product culture fix inferred. The work
  row ID is Document.1, not archival document ID1001; fixed test locator. Exact final
  main/child/language run passes, old failures retained.
- Callback cancellation fixture initially waited on a latest-operation queue before
  releasing its artificial old provider; the300s owned job cleaned it. Corrected the
  fixture sequencing; product LatestOperation was not changed.
- Catalog/DocumentNode test fixtures initially had no matching grouped/linked rows;
  supplied explicit legacy path and source-linked fixtures. All20 final cases pass.
- First TCP provider proof assumed different socket causes10053/10054 must deduplicate;
  that assumption was invalid. Distinct fingerprints remain distinct. Stable actual
  SQL execution errors prove exact0/29/30 admission without normalizing provider causes.
- Cold proof initially supplied a file as archive root and the unsupported protocol
  format alias TIFF. Corrected fixture archive structure and original wire format TIF;
  worker/decoder behavior and deadlines were not changed. These were setup failures.
- Console/tray proof initially opened a live log without sharing; reader now uses
  FileShare.ReadWrite/Delete. Notify proof initially held a stale menu tree after a
  popup closed; reacquired the owned main. Passed UDP run records1 notice opened and
 2 accepted packets after Notify OFF; earlier0 popup-event count was not promoted.
- First early-cancel GUI attempt posted close to a UIA splash peer but reached main
  and timed out; its winning splash completion reason was not instrumented. Source
  review found an unhandled cancellation window between final construction and Show
  join. The corrected join is covered by deterministic actual compiled-method tests;
  native HWND capture avoids consuming the fast splash lifetime and actual cancel
  now exits0. Do not infer stronger causality from the old GUI receipt alone.
- First shared readiness run passed the original SharedAccess target, then failed to
  return through Work/Catalog. Logs show cancelled Work read followed by shared reads;
  retained inactive IsSelected restored during BuildTree could steal tree navigation.
  The visual active-source guard and regression fix this observed defect. Original
  historical Menu.SharedAccess/native worker/DPI failures remain separate findings.

First raw artifacts and supervisor cleanup receipts remain in private TEMP; selected
safe failure descriptions/normal-vs-forced cleanup are enumerated in report.json.
No sleep/timeout increase, foreign activation/cleanup or permission bypass was used.

## Remaining gates and ownership

No independent coding work is waiting for B. B's immutable native/save/forms package
and the combined composition still need coordinator review/integration. Its business
roots (NativeDocumentSaveDesktop*, ArchiveMutations, ElectronicForms, functional editor
bridges, MainWindow.Features/ElectronicForms, DocumentWindow.Actions) were not edited.
Common CSV/state/AGENTS/sole DIV register were not changed. DIV166–169 are proposals,
not invented user confirmations. Protected user DocumentEditingHostService.cs in the
original checkout, legacy and sealed ZIPs were not touched.

The original MessageOnEndSign preference needs B's exact signature consumer seam;
no enabled empty setting is exposed. Persons is an independent deferred port, but a
native fax-recipient editor is absent in accepted source; this is a named integration
gate. Real domain/ordinary operator, SQL2008R2, approved browser/HTTP callback/news,
printer/fax/mail/UDC/scanner devices/accounts and native150/200/high-contrast profiles
remain external gates. DS_buh is user-confirmed unavailable and was not retried.
New RC/package publication is USER_DEFERRED. B20 and the separate post-B20 full
UI/performance audit remain open over these gates.

Every final invocation used a unique Local mutex, PID/starttime/session owned-job
supervision and finite deadlines. All successful final receipts prove whole owned
tree/pipes drained, normal exit and returned mutex. No common stand lease is held.
