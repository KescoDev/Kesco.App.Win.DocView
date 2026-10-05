# B09 — original full-path RPC and settings effects (DIV-032)

Assignment05.10.2026 before code. Full DocumentDALC.GetDocPath/GetFullPath,
MainFormDialog.RealSelectDBDoc/SelectDBDoc/ChoosePathAndDoc/On_Return and
FolderTree.SelectCatalogNode read, together with whole sp_DocFullPath snapshot.
Own provider resolve predicate removes source SavedAt-vs-DocumentDate behavior
and source settings effects; restore original RPC, not a replacement matcher.

- Exact sp_DocFullPath, @Path VarChar original captured string/noSize, @Kod Int,
  @FullPath VarChar explicit SQL NULL/InputOutput/Size2000, @ValidKod TinyInt SQL
  NULL/InputOutput/noSize. No new output/return parameter or outer transaction.
  Existing catalog calls preserve their supplied canonical path. A separate neutral
  captured hint supports original noncatalog context strings unchanged, never an
  invented replacement prefix or implicit organization switch. Maximum50 before
  dispatch; raw hints/outputs are private, never diagnostics or filesystem paths.
- Original procedure owns matching/unordered person choice/type route and the
  SavedAt date check. A noncatalog source hint can reset document date filter to0;
  keep that original server operation, never write the setting from the client.
  Same catalog hint does not reset it. Archive-date filtering remains the original
  tree/list behavior, not an added resolve predicate.
- Before dispatch, read-only captured preferences/unique actor guard, not atomic
  authority. After successful original response, independent ten-second read-only
  settings receipt survives late caller cancellation, no sp_Настройки/activity
  replay. Accept only unchanged context or the exact original noncatalog date0
  effect; concurrent organization/grouping/sublevel/archive changes require refresh.
  Full-path/flag validation follows normal completion; failed/cancelled/invalid
  response marks possible source effects, no retry/fake rollback/partial route.
- Decode source space-separated full route (<=2000/131steps), strict known path,
  root/end/unique bounds. Client exposes no document route when source ValidKod=0,
  preserving existing safe denied outcome (DIV-070); no own SQL matcher or rights
  write. Existing saved path restoration uses original GetFullPath (@Kod0), then
  independently checks actual lazy child visibility. Missing target remains typed
  unavailable, no silent root fallback in the provider.
- Return reconciled session only when source settings changed. Portable MVVM adopts
  it and rebuilds lazy root/history before navigation; no stale page/card under new
  filters, and no own settings write. Existing visual tree/grid layout unchanged.
- Explicit simulator supports source hint/date decision using separately captured
  SavedAt; unknown SavedAt with active filter fails before changing its state.
  Simulator source timestamps are fixture facts, not guesses from image archive
  dates. Ordinary old fixtures with filter0 require no extra timestamp.

After logic/visual: actual original wire/outputs/source route, SavedAt mismatch and
noncatalog server date-reset vs catalog no-reset, receipt/cancel/lost-response/
concurrent settings changes, empty/invalid/missing route, root restoration Kod0,
portable reconciled session and simulator clock cases. Original triggers enabled;
stand mutations external rollback only. GUI foreground currently unavailable,
acceptance pending; production/SQL2008R2 still separate. Format/build/plan/local
commit then source DIV-058 and remaining B13 migration, no stop at commit.

Additional source caller proof before implementation: MainFormDialog.SelectDBDoc defaults to '|'; the DocGrid person command passes '|\\L:person' regardless of grouping order. sp_DocFullPath intentionally treats this as a hint and rebuilds the route using current grouping. Input hint need not be an already expandable grouping-prefix path. Preserve explicit person hint for TL; validate the returned route instead. Main Work/Found/DocumentNode-to-catalog default uses original root, not a stale last catalog selection. Same-catalog navigation preserves its captured path. No new DB operation or write introduced.

DIV-032 current correction: original sp_DocFullPath restored, including source SavedAt matching, raw partial-person/noncatalog hints and server-owned date-filter reset. Independent finite receipt and portable MVVM preserve verified effects after late cancellation; unknown outcomes require refresh, never retry or fake rollback. 87 selected tests PASS/0SKIP16s, including actual original SQL, rollback-only effects, lost response/receipt failure/concurrent settings, source outputs and TL person hints. Current GUI foreground gate and production/SQL2008R2 acceptance remain pending.
Focused format/verify and full Release passed0warnings/errors4.40s; plan21areas/42scenarios and all125DIV fingerprints consistent. No new GUI acceptance or production parity claimed.
