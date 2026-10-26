# Legacy Disk empty diagnostic fixture

Compile-only; **NOT_RUN**. Exact pins and build path: `../legacy-disk-fixture-build-v1-2026-10-26.json`. Root must obtain code-review clearance and coordinate desktop before launch. Original source/binary/config are unchanged; source-to-binary equivalence remains UNKNOWN.

Real `DocumentEnvironment.Init()` creates only the inspected resources/profile state, PersonWord, BackgroundWorker (not started) and empty PrinterList Hashtable. All HKCU work occurs under the fresh process-local QA redirect retained through process exit. No connection globals are set. The real public `SendDocumentsFromArchiveDialog(Disk, emptyDocumentsCollection, null)` constructor executes InitializeComponent, its own Show() and Load. No uninitialized-object/InitializeComponent-only/IL bypass or fake controls exist.

After auto-Show returns, readonly guards require disconnected state, real loaded layout settings, no Email control, real Download control, empty input and actual form collections, zero editor pages/no image and printer LoadStarted=false. A queued first-loop callback repeats those guards and records real geometry/font/DPI. No Download, mail, print/scanner, help/browser, add-document/catalog or edit action is invoked. Any exception exits78 before logger continuation and is a diagnostic failure, never a baseline PASS. These checks are not a network/SQL sandbox and do not replace binary/source provenance.

Root must invoke the bounded supervisor rather than the executable directly:

```powershell
pwsh -NoProfile -File '<build>\Run-LegacyDiskFixture.ps1' `
  -FixtureExecutable '<build>\LegacyDiskFixture.exe' `
  -LegacyExecutable 'C:\Dev\StandRecovery-2026-10-25\legacy-reference\Kesco.App.Win.DocView\bin\Debug\DocView.exe' `
  -OutputDirectory '<fresh absolute QA receipt directory>'
```

The own-process/tree hard deadline is90s independent of UI pumping; UI60s Cancel close is only graceful completion. Do not activate buttons/menus in this empty initial capture. Registry subtree is retained for audit; the override+handle stay installed through CLR shutdown. Source safety details and blocked ArchiveSave/Email branches remain in the source contract.

This can establish only a diagnostic **empty Disk initial form** reference after an actual capture; it does not cover populated document lists/editor, downloads, Email, normal application startup, physical100/150 without actual runtime evidence, or normal cleanup of a long-lived reused process.
## V3 bounded accessibility observation (CODE REVIEW REQUIRED; NOT RUN)

V1/v2 failed immediately on the first exception, preserving their historical
runtime receipts. V2 localized this distinct post-Load exception to external
MSAA Value retrieval: Accessibility.IAccessible.get_accValue -> WinForms
AccessibleObject getter -> InternalAccessibleObject getter -> PeekMessage ->
Application.Run. No legacy action or logger frame was present.

Microsoft's [IAccessible::get_accValue contract](https://learn.microsoft.com/en-us/previous-versions/ms697312(v=vs.85))
explicitly permits DISP_E_MEMBERNOTFOUND when the object lacks the property.
The [UIA/MSAA mapping](https://github.com/MicrosoftDocs/win32/blob/docs/desktop-src/WinAuto/uiauto-msaa.md)
limits Value to controls supporting the relevant Value/RangeValue pattern.
The historical .NET Framework reference-source URL was inaccessible during this
audit; an exact framework catch is **not proven**. This policy rests on the
actual observed callback stack and documented property contract, not a claim
that all COM exceptions are benign.

V3 returns from the FirstChance observer only for exact COMException/HRESULT
0x80020003, original UI thread, InitialMessageLoopAfterControlDump phase and
live owned form, with the five exact ordered stack fragments above and no
Kesco/logger/mail/click/download/send frame. Stack over32KiB fails closed.
Each event is recorded (first includes full bounded stack), maximum256;
event257 fails. Returning from FirstChance does not catch/replace the actual
exception or provide a property value; its normal callback outcome is unknown
until an actual reviewed runtime completes. ThreadException and
UnhandledException always fail immediately. Every unmatched FirstChance does
too. No limit increase or broader policy is authorized.

Normal constructor/Load guards and initial control dump remain. Explicit
pre-close disconnected/empty-source/zero-editor-pages/no-printer-enumeration
guards and final disconnected state must pass. Root must review this code and
use the unchanged bounded supervisor with a new output directory. Successful
runtime collection would still establish only an empty diagnostic Disk view,
not ordinary app/output behavior or full visual parity.
