# B11/B13 — original Similar RPC restoration

Assignment05.10.2026 before code. Full source: DocumentDALC.GetSimilarDocs,
PropertiesDBDocDialog initial search and SimilarDocsDialog.SearchType/update,
sp_ПохожиеДокументы whole snapshot; creation counterpart already documented in
[B13 assignment](document-creation-similar-assignment.md). DIV-074 correction:
server-visible rule supersedes own XML/Unicode matcher in the existing B11 reader.

- Both persisted editor and creation use one provider-private original RPC builder/
  result mapper. Existing B11 excludes its actual document ID; creation still passes
  original0. Int Type/DocID, NVarChar Number/CSV, DateTime NULL/midnight; TypeDefault
  omits optional similarity parameter, other modes use byte0/1. Driver size inference
  unchanged. Procedure owns collation/varchar conversion/normalization/hierarchy/
  date/person predicates. No wrapper matcher/XML procedure input/new writes.
- Existing exact origin/current actor/type/person visibility preflight remains
  read-only before the RPC. It is neither mutation nor target save authorization.
  Shared/Work scope stays captured; empty successful result differs from denied.
- Native CSV>100 rejected before any RPC; original result>4096 is an all-or-error
  bounded read, never partially accepted. Source inability to represent Unicode
  number remains server-owned, not a new client filter. Hidden rows (Права!=1)
  never leave provider or enter diagnostics. Strict flags/IDs/field limits and
  duplicates, visible deterministic-ID ordering, paged visual metadata only.
- Closed Application capacity error explicitly tells the user to refine conditions.
  Preserve typed error through service, and show it in portable Similar view without
  marking loaded/allowing keep-own or merge; property draft/history unchanged.
  No Found/Work/rights write, no retry, no SQL/result/CSV logging.
- DataAccess existing bounded procedure primitive owns command/connection/reader,
  finite cancellation, original single result set and full completion. SQL test
  fixture implements the same bounded read only inside its owned external rollback;
  this does not define a production transaction strategy.

After whole correction: exact original wire/optional/NULL/current-ID tests;
actual original stand result vs source RPC, hidden/current exclusion/Found unchanged,
capacity before RPC/no partial result, preserved raw input, portable load/draft
failure. Legacy Similar visual list/buttons/mode unchanged. GUI foreground currently
unavailable; finite failure/owned cleanup recorded without parity claim. Focused
format/build/plan/docs/CSV/local commit, then continue source findings and B13.

05.10.2026 current correction:41 focused tests PASS/0SKIP5s, including six actual
original RPC modes/date combinations, original descriptors/omissions/exclusion,
hidden filtering, unchanged Found, capacity without dispatch/partial rows and
portable retained draft without save/merge authorization. External rollback fixture
keeps original triggers enabled. Production SQL2008R2 remains unverified. No new
GUI success claimed: preceding finite native properties run failed on Windows
foreground refusal before input; owned parent fixture Restored=true125/126.

Final focused format/verify and full Release passed (0 warnings/errors,3.29s);81 selected current Similar/property/signature/link/architecture regressions PASS/0SKIP9s. Plan consistency passed21areas/42scenarios; not a parity claim.
