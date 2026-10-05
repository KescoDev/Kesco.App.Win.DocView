# B05.03 — original rule CRUD boundaries (DIV-058)

Assignment05.10.2026 before code. Read active Business/Documents/FolderRule
SaveRule/SqlParameters/Exists/NameExists, PropertiesFolderRuleSearchDialog save,
PropertiesFolderRuleViewDialog selected-delete loop, FolderRuleDALC table mapping,
base DALC.Delete and original tПравилаПапкиДокументов_InsUpd snapshot. The old
DALC.SaveRule is not the active editor; its smaller field set must not replace the
actual thirteen-field Business save contract.

- Preserve unqualified vwПравилаПапкиДокументов, original create destination plus
  all thirteen definition fields; update only those thirteen fields, WHERE actual
  rule ID. No destination/audit writes on edit. Parameters replace original escaped
  literals without broadening writes. Nullable fields remain explicit SQL NULL.
- Original SaveRule uses a single command/connection without a client transaction
  and no returned identity. Preserve its DML boundary. A supplementary read-only
  SCOPE_IDENTITY observation on the same completed insert identifies the candidate
  for a separate authorized post-trigger receipt; it is not an original output,
  a new persisted field or proof that the trigger retained the row. Updates use
  captured actual ID. No OUTPUT/new procedure/rowset write is introduced.
- Full revision, duplicate, encoding, references and current authorization checks
  are read-only preflight. Keep approved own-ID exclusion and client no-op shortcut
  (legacy editor rejects its own duplicate instead of dispatching that update).
  These checks do not provide an atomic CAS or remove the intervening race.
- Source list deletes individual captured IDs in input order through separate
  unqualified view DELETE commands with original Int @ID. Read-only full-selection
  check rejects already stale intent before dispatch; recheck each next revision
  and current actor/folder authority, without write locks/outer transaction.
  No batch XML delete or new writable columns. Current membership/manual apply RPC
  and automatic server delivery remain unchanged.
- After each normal response, an independent ten-second authorized read proves
  actual post-trigger fields or absence. Keep verified delete-prefix count on a
  later failure/cancellation; never claim rollback of earlier commands. Final
  completed series also verifies absence of the whole captured set. Lost/invalid
  response never retries or starts further commands. UI preserves draft/list and
  blocks mutation until explicit reload; no fake whole-action receipt/history.
- Simulator must expose the same partial-series failure/quarantine contract.
  Its copy/publish rule state is a stand mechanism, not native atomicity proof.

After logic/unchanged visual: original write targets/field sets/identity receipt,
raw text/nullable/trigger audit, complete stale preflight and intervening stale or
revoked rights, lost-response/receipt failure/delete-prefix/late cancellation and
portable quarantine regressions. SQL fixtures external rollback only, original
triggers active. Existing GUI foreground gate remains pending; no production or
SQL2008R2 parity claim. Format/build/plan/local commit, then remaining B13 logic.

Current original CRUD restoration:73 selected tests PASS/0SKIP20s, including real SQL thirteen-field writes/nullable/raw text/source-order deletes, stale/full selection, actual rights revocation, lost responses/receipt failures/invalid identity/verified prefixes/late cancellation and portable quarantine; original triggers active, external rollback only. Focused format/verify and full Release0warnings/errors4.29s passed, plan21areas/42scenarios consistent. Current GUI foreground gate and production/SQL2008R2 acceptance pending. Whole B13 logic/test phase remains unfinished.