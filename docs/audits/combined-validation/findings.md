# MERGE-VAL-01 findings and corrections

Validation baseline: `8da6d3a18045e0b3f805866e83f8a917b9a61bd9`, combined A/B ancestry.
The latest direct user instruction authorizes switching to rewrite, rebuilding,
running all tests and fixing errors. This supersedes the assignment's initial
read-only/A-branch restriction. No push to rewrite is authorized or performed.

## Preserved first failures

1. `combined-full-1`: all 2063 cases executed, 2062 passed, one failed;
   native exit 1, 395.27 seconds, no skips. `DesktopWebSelectionTests.
   UnknownIdIsDeniedAndOversizedBodyIsRejectedBeforeValidation` cancelled its
   oversized-body HTTP request with the client's three-second timeout. The
   adapter's body-read and response-write phases each have a five-second budget.
   The isolated unchanged class passed all 16 cases in 2.71 seconds. The test
   client now has a finite 15-second budget covering both phases and scheduling
   margin; security/status assertions and production deadlines are unchanged.
   The corrected class passed 16 cases in 19.05 seconds. The VM scheduling delay
   is not root-caused; this is a test-budget correction, not a proven listener fix.
   The failed request preceded the output performance cases, so those benchmarks
   are not established as its cause.
2. `combined-full-2`: all 2063 cases executed, 2062 passed, one failed;
   native exit 1, 313.09 seconds, no skips. `SkiaPreviewRendererTests.
   RasterFallbackPreservesCpuPixelsAndSourceForEveryUserRotation` failed deleting
   its unique temporary PNG with a Windows sharing violation. The unchanged
   class passed all seven cases in isolation. Codec/stream/renderer scopes are
   already disposed before deletion; static inspection agrees with
   [SkiaSharp's codec ownership contract](https://github.com/mono/SkiaSharp/blob/main/binding/SkiaSharp/SKCodec.cs).
   The source of the conflicting handle has not been identified. Cleanup now
   retries only sharing-violation HRESULT `0x80070020` for at most five seconds,
   reports attempts, asserts removal, and still fails on persistent locks or
   other errors. Pixel/hash assertions are unchanged. This does not prove that
   antivirus, Skia, or any specific external process caused the original lock.

Raw first runs and isolated retries remain outside Git in the private evidence
directory. Neither a green retry nor bounded cleanup erases those observations.

## GUI harness corrections

- Shell previously selected Debug, which could reuse an older branch build.
  It accepts an explicit configuration; combined validation passes Release.
- Shell closure used global `ALT+F4` and failed when Windows denied foreground
  activation. It now posts the existing scoped close action to the verified
  owned HWND, then still requires normal exit zero. This is normal-close
  coverage; it does not claim keyboard-shortcut coverage.
- Both stuck-dropdown regressions referenced a removed search criteria tab and
  combobox, failing before the intentional stall. They now expand the current
  shell's real `Menu.Document` through UIA, assert Expanded, then deliberately
  stall. The independent overall/step watchdogs must fail at that state and
  remove their owned processes. Both corrected negative checks passed; their
  intentional forced cleanup is expected only in these negative harness tests.
- A finite serial outer GUI runner records actual exits and explicit scenario
  success. Additional synthetic pages test actual CefSharp JavaScript selection
  return through both existing transports, rather than equating plain HTML
  rendering with a working selection bridge.

## Scope and gates

The current direct user request authorizes corrections on codex/docview-rewrite. Production changes are limited to thumbnail selection synchronization, canonical page-origin registration, safe selector-opening diagnostics and row-snapshot identity for accessible refreshed grid cells. SQL contracts, database schema, packages, feature activation and B14 production wiring are unchanged. SQL Server 2008 R2, production selector HTML, hardware
GPU acceleration, printers/scanners, production SMTP/EWS and end-to-end B14
output remain their existing integration gates. Local NTFS performance does not
establish UNC throughput. See the final handoff and GUI matrix for actual results.

## Actual application defects exposed by GUI validation

- Large TIFF navigation displayed page 200 while thumbnail 3 remained selected.
  ThumbnailLane now synchronizes the selected item and realized viewport with the
  committed frame, with a reentrancy guard preventing a duplicate navigation.
  NativeContent asserts SelectionPattern reports visible Preview.Thumbnail.200.
  The corrected real 200-page, 116,737,622-byte TIFF scenario passed and its PNG
  was inspected. Full-page cache remains off by default.
- A configured selector page such as /selector was passed to the listener's
  strict origin-only registration. This raised before opening Chromium; the
  editor correctly retained the initial employee list but could never select.
  DesktopWebSelectionRuntime now checks the full page against allowed origins,
  then passes only its authority to the unchanged strict listener. Four new
  cases cover paths/query and rejection of foreign/credential-bearing origins.
  WebSelectionWindow logs only opening exception type/HResult, without URLs,
  capabilities, arbitrary error messages or page contents.

## Additional GUI harness compatibility corrections

The source-style UI intentionally removed several development-only toolbar/status
controls. Scenarios now invoke actual menu/context-menu items in their own PID
and verify actual list metadata, read checkboxes, paging, folder membership and
opposite history-command availability. Virtualized message count comes from
ItemContainerPattern, rather than the number of realized visual rows. Compact
card assertions use the displayed document ID; archive page labels permit their
selected-row suffix. The retired development ClearHistory toolbar command is
explicitly not applicable to the current UI; Application history tests remain.

Native key input focuses its semantic target before requesting activation and
still refuses input unless foreground belongs to the exact scenario PID. No
AttachThreadInput, global focus-lock change or unrelated-window input is used;
see Microsoft's [activation guidance](https://devblogs.microsoft.com/oldnewthing/20161118-00/?p=94745).
Selector diagnostics capture the owned window before cleanup. The SQL conflict
scenario accepts event-first or command-first detection and checks the actual
frozen-draft error text. Existing dirty/cancel/discard/reopen assertions remain.

An attempted incremental build overlapped a diagnostic GUI run and could not
replace the owned main EXE (MSB3026/MSB3027). It is recorded as a failed operation,
not a source compilation defect or green build. The completed GUI run released
its processes; the subsequent serialized rebuild passed with zero warnings/errors.
Final verification uses serialized builds, test runs and GUI execution.
Further stand regressions kept outside Git include the 10-second initial web
UIA invocation timeout, selector lookup skipping nested owned windows, and the
list-item caption residing in its Text peer rather than ListItem.Name. The final
synthetic page uses a finite readiness handshake before returning through the
unchanged callback contract; only actual returned desktop captions are accepted.
Both real CefSharp return transports completed normally in gui-recheck5.

The long Editor scenario exposed external UIA client ElementNotEnabled on an
independent entry that its existing scoped peer successfully invoked. The test
uses that actual scoped InvokePattern under its supervisor; no application
command is called directly. Native picker dismissal is now verified using the
captured live HWND, avoiding a desktop tree query on a destroyed dialog provider.
Full Editor completed all 22 checks in 200.38 seconds, including actual TIFF import,
mixed PDF prepare/undo, dirty Cancel/Discard, native 200-page preparation busy-close,
source hashes and main/worker exit. Provider root causes are not claimed proven.

The SQL-notifications archive check formerly demanded raw Status text in logs.
Current compliance logging deliberately redacts Status. Under the existing guard
(absent native sender, zero registration rows), the scenario now requires the
owned subscription Warning event with [REDACTED] status and no registration writes.
It completed normally; logging privacy is not relaxed to satisfy an old assertion.
The manual read scenario revealed a presentation accessibility defect after
repeated mark/undo/redo refreshes. The selected UIA peers had seven logical cells
without rendered checkbox descendants, while screenshots showed both selected
rows checked. Refresh generated value-equal ArchiveDocumentRow records; the WPF
item-peer cache can reuse a peer whose weak item reference belongs to a retired
snapshot. This explanation is inferred from the framework source and runtime
symptoms; object lifetime was not independently instrumented. Giving each newly
created row snapshot private equality identity eliminated the reproduced failure:
manual mixed-selection and automatic-read GUI checks both completed normally.
AutomationId remains the stable selection/business identity; no SQL or permission
contract changes. A regression covers distinct equal-metadata refresh snapshots,
selection remapping and rejection of a retired row. Checkbox verification continues
to inspect the actual current UIA row, without model shortcuts or pixel guessing.

Final production corrections affect four files: ThumbnailLane, web-selection
runtime/opening diagnostics, and ArchiveDocumentRow snapshot identity. They retain
existing database accesses, transports, cache settings and layer boundaries.
Framework reference: [WPF ItemAutomationPeer ownership](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Automation/Peers/ItemAutomationPeer.cs).
## Full-run load contamination discovered after the GUI corrections

combined-full-4 executed 2068 cases, passed 2064, failed 4, skipped 0 (360.96s).
The 512MiB performance sample reported 791,511,848 allocated bytes while its
managed live delta was 29,098,304 bytes. TRX timestamps show 1115 OTHER cases
intersecting that process-wide allocation interval. The former class had no
nonparallel collection, so its global counter charged unrelated test allocations
to the publisher. Performance measurements now have an xUnit nonparallel
collection; all sizes, buffer/hash/ownership assertions and thresholds remain.
DocumentSaveStandRuntimeTests also lacked the existing Decoder processes
collection despite launching the real worker. One initialization hit the existing
10-second private-catalog deadline. Those native lifecycle tests now join the
established collection; no application timeout is raised.
Two SchemaGuard parser unit tests reported FileNotFound for their referenced
assembly even though its DLL and deps entry existed after the run. This transient
load failure has no proven cause; isolated and subsequent full evidence are
reported separately. No database schema/column check was enabled by these pure
in-memory parser tests or by this task.
The unchanged isolated group executed 10 cases: save/performance passed, both
SchemaGuard cases failed again. Investigation identified a corrupt copied test
artifact, not absent SQL schema: tests/bin/.../DocView.SchemaGuard.dll began with
E2-BA-CE-F8 rather than the PE MZ header and had SHA256
5E54ED59B4795D56380C6EC938021B14C93077560EB5B57D08CE0C6D406B485E.
The tool's bin and obj assemblies were healthy and identical (MZ header, SHA256
6B395526D138403DEC80EFD5575B981C55A5537FF36B1AB3298FF4CE0A5D7B3E).
There were no hard links to the damaged test copy. The damaged bytes are retained
privately; the final solution is cleaned/rebuilt and reference-copy hashes checked
before and after testing. The cause of artifact corruption is not independently
established; no fabricated source/SQL fix is made for it.
## Final GUI desktop gate and correction

The first cc34d2d final GUI attempt was interrupted: ten of 53 cases completed,
six passed/four failed; TypeLookup interrupted and remaining cases unstarted.
Native foreground PID/HWND zero prevented the driver self-test and deliberate
stuck-menu watchdog cases from reaching their expected states. QUSER showed
Nick/session 10 Active and InputDesktop Default; the exact Windows/RDP cause
was not established. Only the verified owned parent tree was cleaned up.
After the user explicitly opened/expanded/unlocked session 10, the unchanged
driver passed in 2.77 seconds. No safeguard or machine setting was bypassed.

The fresh unfiltered gui-final-all-2 batch then executed all 53 cases: 52 passed,
EditorConflict failed at its exact status assertion (45.02 seconds, exit 1).
The actual screenshot showed the frozen source with disabled mutation/history
buttons and the Application message: source changed, draft retained, conflict
must be resolved. Logs recorded access outcome Conflict, baseline frozen, action
Unavailable. Description restoration, unchanged source and original enabled
audit triggers were verified by that failed run's cleanup receipt.

The Application command completion and asynchronous ViewModel state projection
publish two existing safe descriptions of the same frozen state. Either can be
last. The scenario incorrectly required only the projection wording. Tool-only
97ad3bd accepts precisely those two messages, records the actual message, and
retains disabled rotation/undo, Cancel keeping the frozen dirty owner, explicit
Discard draining it, clean fresh reopen and actual app/worker shutdown checks.
The finite supervised repeat passed all five checks in 20.72 seconds; cleanup
again restored Description and verified source unchanged/audit triggers enabled.
No production code, SQL contract, threshold or timeout changed for this correction.

The supplementary native-key read-mark scenario also passed (30.75 seconds),
including real Space input and a second Space never marking read as unread.
Final required scenario coverage is 53/53 with the explicit repeat, plus this
supplement. All first failures and the interrupted run remain private evidence.
The batch's original exit 1 is preserved; final source/binary identities and
per-case results are reported separately in the GUI matrix.
