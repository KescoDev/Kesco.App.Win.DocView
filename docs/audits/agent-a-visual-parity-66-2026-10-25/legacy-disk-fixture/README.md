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