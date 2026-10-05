# B09 — original catalog metadata RPC restoration (DIV-031)

Assignment05.10.2026 before code. Read full DocTreeSPDALC.GetTreeSubNodes,
CatalogNode.LoadSubNodes/CreateSubNode/CatalogNodeType, DocumentDALC.GetDocs,
DocGrid.loader_CatalogDocs and the whole original sp_TreeSubNodes/sp_DocsList
snapshot. Both wrappers send only @Path VarChar, no explicit Size/CodesOnly,
original unqualified procedure name and no client transaction.

The current provider replaced both procedures with its own predicate/paging SQL.
Restore original calls; procedure owns settings-based filters, language, tree
order and server fallback settings initialization. Docs display returns TOP1001
without ORDER BY; never use CodesOnly=1 to extend that display result. Client
sort/pagination covers only the original bounded metadata, with a visible limit
notice when1001 rows arrive. Tree visual still creates viewport pages only.

- Add a dedicated DataAccess original catalog-metadata read capability restricted
  to these two procedures. Share bounded command/reader code with read-only RPCs,
  but document possible original settings effects, empty/no result sets and failure/
  cancellation/overflow uncertainty. No file/mutation workflow uses this primitive.
  Ambient client transactions rejected; no retry/DDL/new server operation.
- Native children max4096 all-or-error; no partial tree. Display max1001 with
  source TOP retained. Exact positive IDs/known kind/flags/field lengths/duplicate
  path validation before neutral models. Path0 person maps internal/no-person using
  captured organization; source types100..104 kept distinct from neutral enum.
  Original child order is preserved; Locate seeks inside that same bounded result.
- Current full-preference/unique-actor read-only checks before and after RPC guard
  stale results, not atomic authority. No own client settings/audit assignment.
  Results never imply access to cards/images or permission to save; existing exact
  metadata/content authorization remains independent. DIV-032 resolve reviewed next.
- Sort original display metadata in client, preserving raw values, bounded sort
  terms and stable document ID. Do not change the selected server set. Optional
  original accounting column may be absent and maps empty. No document payload,
  captions/paths/preferences/SQL enters diagnostics. Owned cancellation/deadline.
- Existing WPF tree/grid placement unchanged; portable page status discloses
  original result limit. Capacity warning retains current state and calls for
  explicit refresh if original settings effects are possible.

After whole correction: regression tests original VarChar/noSize/noCodesOnly,
actual tree/docs hierarchy/groupings vs RPC; source1001 display bound, client
sort/page, no-result and optional accounting column, capacity/stale response and
failure uncertainty. Original triggers/rollback-only SQL fixtures; finite owned
GUI once Windows permits foreground. No GUI/production parity from compilation.
Focused format/verify/build/plan/docs/CSV/local commit; continue DIV-032/058/B13.

Current correction:57 focused regressions PASS/0SKIP29s, including actual TOP1001 on1050 additional synthetic rows, no-result/optional column, source descriptors, capacity/lost response/current-context changes and portable limit/quarantine. Original triggers stay enabled; SQL effects external rollback only. One initial failure was a fixture raw SQLException on stale preflight; typed scalar guard now yields closed CatalogAccessException, and rerun passed. GUI remains pending from known Windows foreground refusal.

Expanded verification:61 tests PASS/0SKIP13s, including native autocommit DataAccess parser/completion and unchanged pre-existing settings. Initial expanded run failed two fixture assumptions: a scalar parser shape instead of production row class, and absence of settings after restored startup. Source-shaped native row projections and rollback-only explicit absent-settings fixture fixed them; production behavior did not change for either adjustment. Release0warnings/errors5.29s and focused format/verify passed; final recheck follows these test corrections.

Final focused format/verify and full Release passed0warnings/errors2.85s; plan consistency passed21areas/42scenarios. No schema/column checks executed. Native GUI acceptance remains pending; continuing DIV-032 and remaining source review.
