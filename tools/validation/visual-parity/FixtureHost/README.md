# Actual product-view fixture host

The unchanged two-argument mode shows the real `NativeSaveArchiveWindow` with
synthetic archive choices. The optional third argument selects a second real view:

```powershell
FixtureHost.exe C:\Dev\StandRecovery-2026-10-25\wpf-search-initial-unique 0 SearchInitial
```

Run the executable from this repository's Native tool output. `SearchInitial`
creates the actual `SourceSearchWindow` (normal, not saved-edit/review-only) and
`FoundSearchViewModel`, `LegacySearchXmlAdapter` and `SearchCriteriaXmlEditor`.
The initial XML is `<Options/>`. The source window's Loaded handler parses and
renders this empty draft; the host waits for a nonbusy category0/options0 state.
Empty synthetic Found/SavedQuery read ports return no records. Every persistence
method refuses the operation; child-edit/save callbacks return Cancel. This is
initial-state visual composition, not search execution, a behavioral proof,
normal app entry or a legacy baseline. No SQL connection/provider is constructed.

`ready.json` pins the actual product and helper assemblies, the audited view
source, theme/culture and runtime control geometry/font/state facts. Source and
binary pins are separate; matching code is not inferred from source paths.
`Controls` retains the identified-controls/FontSize fields used by older archive
smoke tools; `RuntimeControls` also includes visible-tree TextBlocks without IDs.
Geometry is WPF DIP relative to the window client content, not an independently
measured physical monitor DPI. Capture physical pixels with the separately
reviewed Inspector/CU workflow.

The host deliberately sets `ShowInTaskbar=true` for discoverability and labels
that diagnostic override. It does not change product source. Archive mode alone
permits the existing controlled Accept-button shift; SearchInitial requires0.
Write `close.request` into the owned output directory to close/drain the actual
view and controller. The two-minute deadline and user closing the window also
finish the process. `closed.json` records final read/forbidden-effect counters and
zero actual SQL/writes. It closes no unrelated windows or processes.

Build without rebuilding product references or workers:

```powershell
dotnet build tools/validation/visual-parity/FixtureHost/FixtureHost.csproj -c Release -p:DocViewTiffBackend=Native -p:DocViewSkipPublishedWorkers=true -p:BuildProjectReferences=false --no-restore
```

An already-approved Native WPF output is required. This command is a build only;
root owns actual desktop launches/captures and ordinary entry acceptance.
