# Visual parity development tools

These tools stay outside the DocView product dependencies and distribution. They do not connect to SQL, send mail, install global npm packages, change Windows DPI/theme settings, or automate input. UI actions use the official computer-use skill. The FlaUI inspector is read-only.

## Reproduce setup

Run from this directory in PowerShell:

```powershell
.\Setup.ps1 -Build
```

Node 24.22.1 LTS is portable under `%LOCALAPPDATA%\DocViewDevTools`; Setup checks the published ZIP SHA256 and the OpenJS Authenticode signature. Nothing is added to PATH. `npm ci --ignore-scripts` consumes the exact package-lock; FlaUI 5.0.0 has a NuGet lock file. The installed Visual Studio XAML diagnostics and SDK Inspect.exe are reused; Snoop/Accessibility Insights are unnecessary duplicates for the initial work.

PowerShell 7 and .NET 10 SDK are prerequisites. FixtureHost consumes the already-approved
Native WPF output with `BuildProjectReferences=false`; Setup intentionally does not
rebuild the product or workers. Inspector and Node tools are independent of product
builds. `Inventory.ps1 -OutputPath <path>` records actual installed versions, font
hashes, culture and theme without modifying Windows settings.

## Actual product fixture

The fixture displays `DocView.Presentation.Wpf.NativeSaveArchiveWindow`, with synthetic archive captions and no repository/native write authority. It instantiates the unchanged product class through reflection. This is a real product view, not a replacement mock. It is a smoke target, not a legacy baseline or proof of normal application composition.

```powershell
$out='C:\Dev\StandRecovery-2026-10-25\a66-tooling\baseline-host'
.\FixtureHost\bin\tiff\Native\Release\net10.0-windows\FixtureHost.exe $out 0
```

Run on an agreed free desktop. The fixture writes `ready.json`, then remains visible until a `close.request` file appears in its own output directory or its two-minute deadline expires. A second fixture argument `6` intentionally translates the actual Accept button by 6 DIP. This deliberate test defect is local to the fixture process; it never changes product source.

## Read-only inspection and physical PNG

```powershell
.\Inspector\bin\tiff\Native\Release\net10.0-windows\Inspector.exe 12345 UIA3 C:\path\fresh-inspection 10682394
```

Replace PID with the fixture's reported PID. Use UIA2/UIA3 separately for legacy discovery and UIA3 for WPF. No pattern is invoked. The inspector records the exact PID/start time, backend, client bounds, target-window DPI/awareness and bounded UIA tree with client-relative geometry. `client.png`/`window.png` come from actual desktop pixels; keep the target unobscured. No PNG resizing or RenderTargetBitmap substitution occurs. Runtime/source font and layout data supplement UIA's incomplete properties; fixture `ready.json` contains actual WPF font family/size, margins and dimensions.

The optional fourth argument is the actual HWND from the owned fixture's `ready.json`;
the number above is illustrative. It is required for taskbarless windows whose
`Process.MainWindowHandle` is zero. Inspector validates HWND→PID before reading.
It refuses capture if `GetCursorPos` cannot access the desktop or the target is not
foreground. Run-Smoke supervises each inspector process for 30 seconds (the tree
also has 2000-node/24-depth/20-second budgets), then closes only its fixture through
`close.request` and verifies normal exit. A blocked screenshot is never replaced
by a WPF-rendered bitmap or counted as PASS.

## Compare and smoke

```powershell
$node="$env:LOCALAPPDATA\DocViewDevTools\node-v24.22.1-win-x64\node.exe"
& $node .\compare.mjs baseline-inspection actual-inspection fresh-report
& $node .\smoke.mjs baseline-inspection repeat-inspection shifted-inspection fresh-smoke
```

Compare emits reference/actual/50% overlay/diff PNGs, per-control pixel counts/geometry deltas, JSON and a local HTML report. Physical dimensions and DPI must match. The fixed initial pixelmatch threshold is 0.1 with AA exclusion, no masks and no resampling; geometry tolerance is 1 DIP. Smoke requires identical repeat PNGs plus changed pixels and a geometry failure for the shifted real Accept button. Thresholds must be calibrated independently for each legacy/WPF pilot and frozen before product corrections; this smoke does not declare legacy visual parity.

Without a mapping file, exact unique AutomationId matching is only the same-view
smoke mode. Legacy/WPF comparisons use the explicit semantic mapping described in
[SEMANTIC-MAPPING.md](SEMANTIC-MAPPING.md); source candidates are refused until
runtime binding. Technical trees are not compared node-for-node. Unsupported,
custom and owner-drawn UIA information stays a documented gap.

For a desktop-independent comparator check:

```powershell
& $node .\smoke-cli.mjs C:\Dev\StandRecovery-2026-10-25\a66-cli-smoke-unique
```

This authors small PNG/geometry test inputs and verifies zero identical differences
and a six-DIP shifted button. Its receipt explicitly says mock comparator input,
not a product screenshot, UIA proof or legacy baseline. `Run-Smoke.ps1` remains the
separate actual product-view/physical-screen smoke; do not substitute CLI PASS for it.

`TargetWindowDpi` comes from GetDpiForWindow: an unaware legacy window returns96
even on a scaled display. It is never substituted for physical monitor/session
DPI. Inspector records `PhysicalMonitorDpi=null/UNKNOWN` until independent session
evidence exists; geometry coordinates explicitly identify the per-monitor-aware
observer/UIA physical-pixel spaces. Comparator rejects unconfirmed physical DPI
and never rescales a PNG. A reviewed supplemental environment proof is therefore
required before a real legacy/WPF comparison; do not edit or relabel a historical
raw baseline passport to manufacture this proof. CLI unit inputs use an explicitly
authored96-coordinate test scale and make no physical-monitor measurement claim.

Inspector rechecks HWND→PID, foreground, exact window/client screen bounds,
client origin, DPI and awareness immediately before and after physical capture.
Images remain in memory until these checks pass; no successful passport or PNGs
are published for a detected capture race. This does not claim atomic exclusion
of every possible transient occlusion between observations; visually review the
actual image pair before admitting a baseline.
