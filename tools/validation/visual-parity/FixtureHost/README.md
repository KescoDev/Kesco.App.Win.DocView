# Actual product-view fixture host

`DOCVIEW_QA_SOFTWARE_RENDER=1` is an explicit process-local diagnostic override for
sessions where WPF clients capture white despite live UIA trees. It sets WPF
`ProcessRenderMode=SoftwareOnly` before any Window is created and records both
the override and effective process mode in `ready.json`. Unset/empty/0 preserves
the default; other values fail. It changes no product setting, registry key,
backend, desktop scale or PNG dimensions. These are actual desktop captures of
the product views, but the renderer deviation must accompany them; they do not
close ordinary application/default-renderer or physical150% acceptance.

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

## Initial common Email / Disk view

```powershell
FixtureHost.exe C:\Dev\StandRecovery-2026-10-25\wpf-disk-initial-unique 0 DiskInitial
FixtureHost.exe C:\Dev\StandRecovery-2026-10-25\wpf-email-initial-unique 0 EmailInitial
```

Both modes construct the same actual `ImageOutputWindow` and real
`ImageOutputViewModel`, with a genuinely empty `IImageOutputWorkspace`.
`DiskInitial` uses Download, `allowLocalFiles=true` (FreeFolder-compatible entry),
empty destination/reason and no images. `EmailInitial` additionally supplies the
real `MailComposeViewModel`, `MailWorkflow` and `DeliveryCoordinator` with one
synthetic `fixture-sender@example.invalid` sender, no recipients/subject/inline
resources/attachments and an empty local body. No EWS, mailbox configuration,
SQL adapter, imaging worker, file producer or publisher is constructed. The real
WPF rich-text body editor parses only this empty local content.

All workspace admission/seal/destination/download methods, mail facts/preparation/
send/reconcile methods and delivery-journal read/write methods throw and count a
denial. Nothing returns fake transport acceptance or authorizes output. Document/
recipient choosers and file registration are absent, so the actual view returns
without invoking those providers; empty-mail confirmation is explicitly Cancel.
The actual folder-picker UI and local formatting controls are not persistence
ports; initial-only capture must not activate them. No action/child-dialog
behavior is accepted by this fixture. Buttons and layout are the product view,
not a replacement mock form.

`OutputFixture` in ready/closed records empty state, initialization, safe synthetic
sender, local body length, denied operation counts, observed button IDs and owned
release/disposal. The window's normal `CloseOwnedAsync` drains the real model;
its release callback closes the delivery coordinator. Source pins include the
exact common view/model/contracts and Email body/model files where applicable.
ArchiveChoice and SearchInitial argument/lifetime behavior is unchanged.

### Bounded real page-count datasets (source preparation only)

`DOCVIEW_QA_OUTPUT_STATE=PageCount119` or `PageCount1000` with DiskInitial/EmailInitial
creates a new private `local-output-fixture/input/DOCVIEW-TEST-v1-A66-<count>.tif`
under the already approved fixed QA root. Windows WIC repeats the three pinned
E179 authored color frames in order, using TIFF LZW. The generator verifies all
64x96 frame pixels/order and actual WIC count, enforces a 20 MiB encoded budget,
and records byte length/SHA256 plus source/frame pins in
`generated-pagecount-source.json`. Native admission then opens that actual file
through the existing workspace/provider/28-file frozen worker. The expected graph
count changes only for these two explicit datasets; base three-page cases retain
their existing input/count contract. No graph fields or counts are injected.

The generated source hash/length are checked again after readiness and cleanup.
ready/closed include the actual selected identity and read-only graph facts for
each admitted row. No public editor command is executed to create these cases,
and neither state enables publication. These are authored QA sources, not user
corpus or proof of physical DPI/ordinary entry/legacy parity. The root must still
observe real page navigation, displayed counts, Enter and overflow, using fresh
owned evidence. A source/build review is required before GUI execution.

Row facts additionally expose read-only `SourceCurrentPageNumber`, authored page
input text, active page identity and current rendered page/revision. They are
observations of the real editor, never assigned by the fixture. Root must check
these against the actual graph/source order after fixed UI navigation; an edited
ComboBox text alone is insufficient. Disposed-editor facts may lose the rendered
frame, so pre-close observations are required for that comparison.

For Output fixtures only, `before-close-observation.json` is written with
CreateNew immediately before the existing CloseOwnedAsync call. It preserves
actual names/neighbors/selection, row/graph facts and active/rendered page before
editor disposal. It contains actual rendering flags and whether the current
frame page/revision matches the active graph; no stable-frame PASS is inferred
and no editor command is issued. Root must review those values and the captured
screen before accepting navigation. Existing window-close behavior is unchanged.

### MultipleApply: authored native Disk scene for meaningful Apply observation

`DOCVIEW_QA_OUTPUT_STATE=MultipleApply` is DiskInitial only. It admits two actual
three-page copies of the pinned E179 source through the existing Native workspace
and frozen worker. After the initial strong native readiness, the fixture uses
public `SetSelection([page1.Id], page1.Id)` and exactly one
`ColorCommand.ExecuteAsync(EditingColorMode.Grayscale)` on the first editor.
It sets the first row Included=true and second Included=false, then repeats the
same strong metadata/render readiness before ready.json. It verifies original
page IDs/order: first page Gray, first pages2/3 Preserve, all neighbor pages
Preserve and the neighbor revision unchanged. Only the first page remains selected
and active. No Apply or output preparation/seal/save is performed by this setup.

`AuthoredApplyProfile` retains actual before/after graphs, first current page color
and IDs, public setup calls and checked-image choices. Live row facts include
actual selected page IDs/count, active page/current ordinal and graph colors.
Root can compare a real color-only selected-images Apply (first row's all3
included pages Gray, unchecked neighbor untouched) with all-images Apply (both
rows' all3 pages Gray). These are expected intents, not GUI PASS claims. The
product's actual CaptureParameters source reads the current first page's color
and captures all included page IDs for each target image; page selection is not
faked to expand that scope. The fixture does not inject graphs/counts or private
state and grants no publication/SQL/Email authority. Existing Multiple, base
three-page and generated119/1000 behavior stays unchanged.

This demonstrates only safe **WPF diagnostic initial composition** after an
actual launch. It does not repair or authorize the legacy Email constructor's
EWS initialization, establish a real legacy Email baseline, prove populated
editing, send/download behavior, ordinary app entry or visual parity. Root must
review the frozen code before launching; this implementation was built without
GUI/SQL/transport execution.

### ArchiveInitial (full requisites view, initial only)

Run `FixtureHost.exe <fresh-output-directory> 0 ArchiveInitial` only after code
review and root's GUI-slot allocation. This uses the actual internal
`DocumentSaveWindow` constructor and its `ShowAsync` initialization/closed task,
not the smaller `NativeSaveArchiveWindow` archive chooser. Reflection only
crosses the diagnostic assembly's internal-view boundary; no private model
fields or commands are invoked.

The sole input is the owned TestScan TIFF pinned to SHA256
`E179408078971D1F4FCDFE58821D3589DCB122CF97F892CB7216B63697E98AF8`,
3796 bytes (three pages declared by the reviewed fixture contract). The host
checks its length/hash read-only before registering it and after owned release.
Registration does not decode the input or start a worker. No worker executable
is supplied, and the actual artifact provider is disposed after the real window
has disposed its VM/registration. Source files are never removed.

The real VM declares NativeArchive only to obtain the native-shaped directory
controls. Every catalog, creation review, native save, preparation, journal,
server, finalization and follow-up port denies/counts access. No SQL/native
boundary is constructed. Only one explicit in-memory preferences read is
allowed: Work=true, OpenSaved=false, SendMessage=false, no template. These are
**authored fixture defaults**, not measured legacy/DB settings. Initial type,
name, number, date and persons remain empty. Source selection is pre-registered.
No action buttons are activated in this mode's acceptance scope.

The legacy helper's ImageModel alias `DOCVIEW-TEST-v1-A66-ARCHIVE-INITIAL` and
scanDate `2026-10-25T00:00:00Z` are recorded as provenance. WPF local registration
has no corresponding alias/scan-date API (received date is fax-only); the host
does not inject private values. Treat that as fixture-data/API difference,
not a measured layout defect. ready/closed include effect counters, current
model state, source pins and owned release facts. This is a product-view QA
fixture; ordinary native save behavior, actual legacy settings and visual
parity require separate root evidence. Existing modes retain their behavior.

The optional `DOCVIEW_QA_OUTPUT_RESIZE=1` protocol accepts only fresh
`resize-wide.request` / `resize-minimum.request` in this instance's private output.
It maximizes this same product Window or returns it to its declared MinWidth/MinHeight,
then awaits bounded dispatcher idle and writes getter-only `resize-*.json` geometry.
It performs no editor commands, input, DPI changes or arbitrary dimensions.
These observations occur after initial readiness and do not claim fresh behavioral
or visual acceptance. Resize/report failure still runs mandatory owned cleanup.

`DOCVIEW_QA_CAPTURE_RENDER_TREE=1` optionally writes `offscreen-live-tree.png`
and a render-tier/session/DPI receipt after initial strong readiness. This renders
the actual live content tree offscreen at its observed size; it is deliberately
not a physical-screen screenshot or parity evidence. Compare it with a separate
owned screen capture to investigate blank default-renderer frames. The option
does not change RenderMode, DPI, layout, focus or editor commands. Failure uses
the same mandatory owned cleanup and does not produce an acceptance claim.
