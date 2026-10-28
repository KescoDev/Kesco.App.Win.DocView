# A66 bounded physical interaction driver — API v1

This is a developer QA tool, with no product references. Only the root coordinator
runs it after desktop coordination. Building never launches a GUI. It does not
launch, activate, resize, move, kill, or close an arbitrary application. Its only
owned-fixture close protocol is `close.request`; legacy Escape can close the exact
root, in which case a missing after snapshot remains incomplete evidence.

Build using existing locally cached official packages (FlaUI Core/UIA3 **5.0.0**,
transitive hashes in `packages.lock.json`):

```powershell
dotnet restore tools/validation/visual-parity/InteractionDriver/InteractionDriver.csproj -p:Configuration=Release -p:DocViewTiffBackend=Native --source C:/Users/devadmin/.nuget/packages --locked-mode
dotnet build tools/validation/visual-parity/InteractionDriver/InteractionDriver.csproj -c Release -p:DocViewTiffBackend=Native --no-restore
```

Run only through the PowerShell 7 supervisor:

```powershell
& tools/validation/visual-parity/InteractionDriver/Run-Interaction.ps1 -RequestFile C:/Dev/StandRecovery-2026-10-25/<new-owned-case>/request.json
```

The default deadline is 28 seconds (5–28 configurable); the wrapper kills only its
new driver process tree, never the target. UIA connection/transaction timeouts are
2 seconds and the driver checks a 22-second internal budget. UIA/COM can still
block, so the external supervisor is required. A timeout is incomplete evidence.

All request, ownership, ready, observation and output paths must be absolute paths
below `C:\Dev\StandRecovery-*\`. Request and ownership receipts are authored by
the root coordinator for its newly owned QA fixture; they are assertions of
ownership, not discovery or independent proof that a process is safe. Never point
them at a production, protected, pre-existing foreign or authentication window.

Request JSON (exact API v1 property names; strings in angle brackets are observed
values, not usable selectors):

```json
{
  "Command": "inspect",
  "OwnershipFile": "C:\\Dev\\StandRecovery-2026-10-25\\<case>\\ownership.json",
  "OutputDirectory": "C:\\Dev\\StandRecovery-2026-10-25\\<case>\\inspect-1",
  "AutomationId": "",
  "Role": "",
  "Key": ""
}
```

`OutputDirectory` must not exist. The root fixture ownership receipt is:

```json
{
  "SchemaVersion": 1,
  "Purpose": "A66_ROOT_OWNED_FIXTURE",
  "RootCreatedProcess": true,
  "Pid": 12345,
  "WindowHandle": 123456,
  "ProcessStartedUtc": "<exact Process.StartTime.ToUniversalTime() in O format>",
  "Executable": "<exact owned helper executable path>",
  "ReadyFile": "C:\\Dev\\StandRecovery-2026-10-25\\<case>\\host\\ready.json",
  "ExpectedRootAutomationId": "<observed root ID; empty string is allowed>",
  "Scenario": "Search",
  "AllowedControls": []
}
```

`ReadyFile` must contain exact `Pid` and `WindowHandle`. For legacy fixtures that
only emit a runtime log, the root may write a ready adapter **after** observing and
binding the exact owned HWND; retain the original supervisor/runtime evidence.
The driver separately checks process start time, executable, HWND→PID, visibility,
foreground, stable physical window rectangle and root UIA ID. `FixtureHost` must
be the sibling diagnostic project's build; legacy image names must match
`Legacy*Fixture` with optional version suffix and live under the QA path.

First run `inspect` with no allowlist. It produces native-size desktop captures
`before.png`/`after.png`, corresponding UIA `.json` snapshots and `result.json`.
Each snapshot includes root, current in-root focus, nodes, enabled/offscreen/focus
properties, value/selected state, bounds and supported patterns. No patterns are
invoked. Obscuration of read-only screenshots must be assessed by the coordinator.

For a later one-operation input request add an allowlist item from that observation:

```json
{
  "Role": "search-category",
  "AutomationId": "<observed nonempty ID>",
  "ControlType": "TreeItem",
  "Name": "<exact observed name>",
  "ObservationFile": "C:\\Dev\\StandRecovery-2026-10-25\\<case>\\inspect-1\\before.json"
}
```

Input requests require exact matching `AutomationId` and `Role`. The observation's
`Pid`/`WindowHandle` must match; the exact ID must occur once with the authored
type/name in both observed and live trees. Missing, ambiguous, disabled, offscreen
or out-of-root controls are refused. Read-only Inspector passports are also accepted
as observations because they expose the same `Nodes`/ID/type/name fields.

| Command | Scope |
| --- | --- |
| `inspect` | Owned Search/Archive/Output fixture; read-only snapshots |
| `activate-owned` | One legitimate physical HTCAPTION click on the exact ready-bound owned fixture; optional own HWND_TOP raise without activation; no coordinates/selectors supplied |
| `click-safe-control` | Physical click on one observed allowlisted control |
| `keys` | One `Tab`, `ShiftTab`, `Escape`, `Up`, `Down`, `Left`, `Right`; selected control must already have focus except Escape (any in-root focus); arrows only `search-category` |
| `date` | Physical click on `archive-date` Edit, Ctrl+A, Unicode **25.10.2026**, no Enter/Accept |
| `close-request` | Write a new adjacent `close.request` for exact owned FixtureHost only |
| `display-inspect` | Exact root-owned `SystemSettings` PID/HWND, `Scenario: Display`, read-only selected scale ComboBox; no input/settings changes |

For `display-inspect`, use `AutomationId` from the root's actual observation of
the display-page scale ComboBox. The driver requires one matching ComboBox; it
does not invent IDs, open Settings, navigate pages, expand the combo or alter its
value. `ReadyFile` is unused only for this separate inventory command. The normal
root PID/start-time/image/foreground/expected-ID binding still applies.

Allowed role/type combinations:

| Scenario | Role | UIA ControlType |
| --- | --- | --- |
| Search | `search-category` | TreeItem / ListItem / TabItem |
| Search | `search-field` | Edit / ComboBox / Tree |
| Archive | `archive-date` | Edit |
| Archive | `archive-calendar` | Button |
| Output | `output-tab` | TabItem named exactly Editing / Output / Редактирование / Выгрузка / Вывод / Отправка |

There are no Enter/Space/accept/send/download/add-file/save/print/scanner commands.
An additional hard deny rejects effectful action IDs and names. Only safe tab
labels permit the word `Отправка`; the effectful Send button is never eligible.
The coordinator must bind a calendar role to the observed drop-down button rather
than another button. An open native calendar/popup that changes foreground to a
different HWND is refused; extend only after actual ownership observation/review.

Physical mouse input checks the exact root or native child at the point plus UIA
hit-test descent from the selected safe control before and after cursor movement.
Before every input batch the driver reads `GetAsyncKeyState` down-state bits and
refuses held generic/left/right Alt, Ctrl, Shift, either Win key, any of the five
mouse buttons, or a virtual key that its own batch will press. It then revalidates
root identity/foreground/rectangle/focus ownership and any physical hit point,
and checks the input states again immediately before `SendInput`. Physical clicks
also require that the cursor remains at the authored point. These checks reduce
the concurrent-input race; they do not reserve the desktop against a user pressing
a key after the last check. Coordinate a quiet desktop for each operation.

Each authored chord includes both down/up events. After the batch, the driver
records the checked keys/buttons again and fails with partial evidence if any
remain held. It never sends corrective releases, because those could release user
input. Input-state guards are retained in `Events` with their batch and phase.
Native `SendInput` requested and accepted counts are retained. Partial batches are
recorded and never retried; modifier state after partial input requires coordinator
assessment. The tool does not claim that an accepted event caused expected behavior.

`result.json` uses `Status: OBSERVED`; failures retain `failure.json` with
`FAILED_OR_PARTIAL`. The wrapper adds `driver-supervisor.json` with timeout/exit
and `OBSERVED_REQUIRES_REVIEW`, `FAILED_OR_PARTIAL` or `TIMED_OUT_INCOMPLETE`.
No artifact declares actual GUI success, parity acceptance, or functional PASS.
The root compares before/after focus/value/selection/captures and fixture receipts.

The additive caption activation protocol and source-only acceptance boundary are
specified in [OWNED-CAPTION.md](OWNED-CAPTION.md). Other commands retain their
original exact-foreground requirements; Settings is never an activation target.

Source/build verification on 2026-10-27: offline locked restore and Native Release
build passed with zero warnings/errors. GUI execution was intentionally delegated
to the root coordinator; this tool has not yet established runtime acceptance.
