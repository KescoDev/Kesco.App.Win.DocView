# B11 — original signature and financial-write boundaries

Source-based correction05.10.2026 before code. References: complete private
DocSignatureDALC.AddSign builder and AddSign/AddStamp/AddStampDSP overloads;
DALC.Delete627–634; SignDocumentPanel.RemoveControl_Click/DeleteSignItem/AddSign;
TransactionDALC.GetCount/DeleteTransaction; original signature/transaction triggers
and sp_ПодписиДокумента. Legacy baseline cda8bc4, legacy/schema unchanged.

## Required implementation

- SqlDocumentSignatureStore uses only INonTransactionalDatabaseExecutor, no
  WriteAsync/serializable/range locks. Full property/content/financial/employee/
  capability review remains read-only, before dispatch. Independent receipt does
  not close the preflight/write race or imply atomic CAS. Stamp artwork/rotation/
  permission preflight uses the same existing objects without new write locks.
- Original physical ПодписиДокументов INSERT: document/actor/employee-for/type and
  **Дата=GETUTCDATE()**. Image column only for image scope; stamp column only for
  ordinary stamp; Page/X/Y/Zoom/Rotate only for actual geometry. No null writes to
  additional geometry/image/stamp columns on ordinary/form signatures. Int IDs,
  byte Kind, employee-for actor fallback for stamp/DSP. Original @@IDENTITY observed,
  positive integral Int validated against an independently read exact actual row;
  no invented set-difference identity after a lost/invalid response. Existing server
  insertion owns its actual angle/audit/rights and errors. SELECT response envelope
  changes only the private .NET API, not database writes or identity expression.
- Original DELETE FROM ПодписиДокументов WHERE original ID=@ID, Int only. Full
  captured signature/authority preflight before it; never add a new SQL transaction.
- Explicit financial choice first executes original DELETE vwТранзакции WHERE
  КодДокументаПодтверждения=@DocID as its own command. Then independent authorized
  read verifies absence and exact captured signature/content/property/employee
  facts before the separate signature DELETE. Basis transactions unchanged.
  Count warning concerns only actual selected confirmation rows (client DIV).
  Signature-trigger rejection/cancel/lost response after financial delete retains
  financial effects; do not report rollback or create undo for that compound action.
- Normal command response → finite independent10s exact content/authority receipt.
  Caller cancellation after normal final response does not erase proven completion.
  Native receipt for mutable Catalog/Found origin observes the pinned authorized
  document; Work/Shared origins preserve their original scope without fallback.
- Safe typed exception carries MayHaveCommitted and verified financial prefix
  count only, no raw SQL/document/financial payload. After any possible dispatch,
  no resend or fabricated completion/history. MVVM marks history uncertain, retains
  review and shows verified partial financial count; explicit reconciliation before
  another write. Update financial confirmation copy to disclose separate operations.
- Preserve source chooser/removal geometry/employee-for/actual ID history and
  existing post-commit message/read/work semantics; original side effects do not
  become a new client transaction. Stamps reuse this original builder.

## Acceptance after correction

Exact source field/parameter omission/byte/GETUTCDATE/@@IDENTITY assertions through
port with no transaction API. Existing native ordinary/substitute/stamp/history
regressions; response/receipt failure and late cancellation tests; real rollback-
only stand financial-prefix failures without disabling triggers. Partial MVVM
warning/history quarantine test. Source-shaped confirmation layout retained.
Finite owned GUI scenario when interactive foreground works; otherwise record the
actual failed/limited run, continue independent migration. SQL2008R2/production
parity remains unverified. Focused format/build/check, docs/CSV, local commit then
continue remaining source fixes and B13 without stopping.

## Verification05.10.2026

115 focused tests PASS/0SKIP9s after final code cleanup; Release0warnings/errors
6.08s and focused dotnet format/verify PASS. Includes15 new source/fault/portable
regressions: form/image/ordinary/DSP/stamp column omissions, GETUTCDATE/@@IDENTITY,
actual identity, lost/invalid response/read, late cancellation, confirmed financial
prefix after failure/cancel/revocation, preserved basis rows and MVVM status/history
quarantine. Original SQL triggers remained enabled, fixtures externally rolled
back every change. Existing native property/link/signature/stamp/history/service/
architecture tests also passed. Full native properties GUI is being rerun after
the corrected build; its actual outcome and cleanup are recorded separately.
Financial confirmation layout retains its owned wrapped message/two buttons;
the new explanation discloses separate side effects. Financial dialog GUI itself
is not covered by the existing native properties scenario. Production/SQL2008R2
and concurrent legacy runtime parity remain unverified.

Current native GUI **failed/exit1** at the first context-menu key action: Windows
refused owned-window foreground, "no input sent". TEMP
docview-properties-ui-b60e0fcc4c334505a03ed2f1a145a075; parent stand-cleanup.json
confirms Restored=true for125/126. No current signature/financial GUI PASS or
matched visual evidence is claimed. Reconcile this environmental gate when the
interactive session permits foreground activation; independent migration continues.
