# Legacy Disk empty diagnostic fixture

**Current revision v9 (28 October): compile-only, pending medium review and one root-owned execution.**
The two-phase public BeforeSelect census below supersedes v7/v8's incorrect regular/converted census.
The exact bounded populated codec policy supersedes v5/v6 trace-first behavior; their failed
receipts remain historical evidence. No populated baseline, actual TIFF completion or physical-DPI
acceptance is claimed by this revision's build.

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
# Populated Disk diagnostic — 28 October, trace-first revision

The current source accepts only `DOCVIEW_QA_DISK_STATE=Empty|Single|Multiple`; unset means Empty.
This revision is compile-only until root review/execution. It deliberately does **not** allow codec
exceptions: the first controlled populated run records actual owned local context and the exact async
throw stack, then exits78 before the legacy decoder catch/logger continuation. A failed trace is not a
populated baseline. Only a separately reviewed exact worker ownership/frame policy may allow the known
JPEG/GIF/PNG/BMP probes; TIFF failure and all unknown errors must remain fatal.

Single/Multiple copy the fixed own3796-byte/E179 TIFF into fresh retained `input-a`/`input-b` directories
under the owned receipt root, with the same basename `DOCVIEW-TEST-v1-A66-local.tif`. The original is never
passed to legacy. Copies/source are hashed before and after a successful run. No arbitrary input paths,
copy replacement, original rename/move or output save is implemented.

The actual empty Disk constructor still auto-Shows and completes genuine Load. The helper observes its
real editor events, waits for actual queue/timer quiescence, then builds the public FreeFolder collection
and calls the actual selector's public UpdateDocumentsWithDocumentsCollection. CanDownload2 is required
by Disk's genuine admission predicate; CanEmail1 is not a Disk permission. No permission provider is called.

Readiness requires real accepted/tree identities, original FileOperationFinished for each exact own path,
queue/selection-timer quiescence, actual TIFF/count3/source indices0/1/2 and compressed RAM hash. Multiple
selects the second actual document through the public selector; it never assigns an editor model or fakes
tree rows. Public model references and native UIA/desktop captures remain separate evidence.

Disconnected/no Email/no printer, empty destination/reason, no download/choose-path activity, local IDs0,
SendType.None/LogId0/FaxID0/unprinted and unchanged source/copy bytes are required. Close during an active
populated load is deferred only within a ten-second owned drain; incomplete readiness is failure. Actual
form/editor disposal must mark observed image models disposing. Native timers/file watchers remain contained
by dedicated helper process exit; independent in-application lifetime cleanup is not claimed.

Use the existing owned60/90-second supervisor. Wait for `POPULATED_READY` for populated captures, never just
constructor completion. No GUI, SQL, LDAP, Download, Send, printing or original profile access is authorized
by compiling this helper; root coordinates the reviewed runtime. Source/binary equivalence remains UNKNOWN.

## V7 exact owned asynchronous decoder probes

The root-owned v6 Multiple trace failed on `FileFormatException/-2146233033` in JPEG on worker6.
It recorded the actual local input-a context and this original chain:
`BitmapDecoder -> JpegBitmapDecoder -> FindDecoderForTiffAndPlainImageAndSetFormat ->
ImageModel.TryReadTiffJpgPngGifBmp -> TryReadFile -> public string constructor ->
BuildPureImageModelAsFile -> BuildPureImageModel -> BuildImageModelCompleteAndRegisterInCache ->
<>c__DisplayClass45_1.<LoadImageModelUsingCacheAsync>b__0 -> Task/ThreadPool`.
The fixed legacy source probes JPEG/GIF/PNG/BMP at ReadWriteDrawExtensions.cs164/172/180/188,
catches each probe locally, then tries TIFF. ImageModel.cs1682/1581/274 and
DocViewImageEditor.cs411/449/174/250 provide the exact source-backed owning call chain.
JPEG has actual throw-stack evidence; the other three probe callsites have source evidence and
remain subject to the first actual v7 run. Original source/binary equivalence remains UNKNOWN.

V7 returns from the FirstChance **observer**, without catching or replacing the exception, only for
that exact exception type/HRESULT and one of those four consecutive decoder families. It requires
the exact20-frame decoder/model/editor/Task/ThreadPool suffix, fixed original source paths and lines,
stack length at most32KiB, `OwnedLocalPopulationAsync`, a real non-UI thread-pool worker and a
published live-owned-form flag. All logger/error/DB/TIFF/unknown or different-chain exceptions remain
fatal; ThreadException and UnhandledException still always fail. No Archive constructor or UI-thread
phase allowance is borrowed. The existing optional MSAA Value policy is unchanged.

Before the selector can dispatch a worker, the UI thread seals the complete1/2-input census from
the genuine public FreeFolder collection: exact distinct own paths, document/item references,
CanDownload2, IDs0 and parent identity. UI lifecycle events publish form liveness. The worker does
not read any Control getter, invoke UI work or enumerate mutable UI collections: it reads only the
editor's plain `documentModelCurrent`/`documentModelItemCurrent` fields, matches the sealed reference
pair, rechecks source/all-copy3796/E179 hashes, then rechecks the reference pair and phase/liveness.
This is bounded process/census/current-context/source-stack proof; it does **not** inspect the
constructor's managed argument local or establish source/binary equivalence. An unproven/racing
context fails closed.

Each path must produce JPEG→GIF→PNG→BMP exactly once, on the same worker. Each family is limited to1
observation for Single or2 for Multiple; total maxima4/8. Every matched exception logs its exact stack,
owned context, phase and budgets. The original decoder catch continues normally; no successful
format/model/result is injected. Real FileOperationFinished must subsequently prove TIFF/count3,
source indices0/1/2, compressed RAM E179 and all four observations for that path. Populated readiness
and pre-close require the full completed census, queue quiescence, unchanged source/copy hashes and
all earlier no-action/disconnected guards. Actual model disposal remains separately required.

Build v7 compiles only and does not launch the helper, legacy app or any window. Root must review
the new source/pins and execute a fresh case through the same bounded owned-process supervisor.

## V9 regular provenance and converted BeforeSelect census

Actual v8 failed before dispatch: regular `DocumentModel` has no `ValidImages` property. The
source also proves that `DocumentModelToSend` and its item are new references. V7/v8 do not establish
a working populated baseline. V9 does not add an arbitrary getter fallback or weaken converted
model/item checks.

Phase1 seals the complete1/2-input **regular** provenance before the public update: exact
DocumentModel type, FreeFolder/FileName/caption/ID0/CanDownload2 and fixed source/copy hashes.
Regular `ValidImages` and regular-item `DocumentID` are not contracts at this layer; the original
selector may tune those base models. Its `UpdateDocumentsWithDocumentsCollection` starts Task work
immediately, so a binding after that method returns would not prove ordering.

Phase2 uses the real public `TreeView.BeforeSelect` event, subscribed before update. On the UI thread,
it snapshots the actual form's synchronized ToSend collection under its public SyncRoot, then releases
the lock before inspecting model getters or reading hashes. Only a complete1/2-entry snapshot may be
sealed. Each exact DocumentModelToSend/DocumentModelItemToSend pair must match unique phase1 path,
source/caption/rights/IDs0; its item must have the actual parent reference, matching OriginFileName and
no Error. A second synchronized snapshot must preserve all references, and the BeforeSelect node
must belong to the complete census. Later pre-ready selection verifies the same sealed references.

Source ordering: SelectImagesControl.cs385 registers AfterSelect→TryNotifyOfSelectedNode; lines924–929
first notify NULL/reset then start the genuine timer. Timer905–912 later emits the positive node;
946/950→SendDocumentsFromArchiveDialog.SelectImage591→SendFromArchiveDialogImageEditor37–45 starts
the file load. BeforeSelect is synchronous before AfterSelect, with no helper message pumping. The
helper never stops/reconfigures a timer, cancels/delays a selection, replaces/reorders an existing
handler or writes a private model/collection. This observation is not a private injection seam.

An early incomplete BeforeSelect leaves the census **unsealed** and lets the original selection
continue. There is no poll binding, timer-delay assumption or retry. If decoder execution reaches
FirstChance before a complete BeforeSelect binding, the helper records
`BLOCKED_CONVERTED_CENSUS_BEFORE_DECODER` and exits78. Root has authorized one reviewed v9 attempt;
failure to expose the complete seam means the populated baseline is BLOCKED by instrumentation,
without widening the observer or retrying until it passes.

DocumentInitParameters(DocumentModelBase) copies source fields, and the ToSend file item sets
OriginFileName from its new parent's FileName. No original-base reference backlink exists; the
provenance claim is the controlled complete input inventory plus copied unique path/metadata,
not constructor-local or original-parent-reference instrumentation. All exact async stack, four-probe
order/budget, actual TIFF3/RAM E179/completion, unchanged-file and disposal requirements remain.
