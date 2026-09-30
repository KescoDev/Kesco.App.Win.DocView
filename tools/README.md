# Development tools

Run these commands from `C:\docView_migration\docView` in Windows PowerShell.
The .NET 10 SDK and Windows Desktop runtime are already available on this stand.

```powershell
dotnet build '.\Архив документов.sln'
.\tools\Invoke-DocViewUi.ps1 -Action self-test
.\tools\Test-DocViewShell.ps1
```

The first test verifies UIA inspection, setting text, invoking a button, native
keyboard, mouse click and drag, rejected invalid targets/selectors/coordinates,
and a window PNG. The second verifies only new-shell startup, identities,
capture and normal close. Neither establishes DocView functional parity.

Find a DocView window, then use its explicit process ID and, for a dialog,
window handle from `list`:

```powershell
.\tools\Invoke-DocViewUi.ps1 -Action list
$targetProcessId = 1234 # Replace with the actual test application's PID.
.\tools\Invoke-DocViewUi.ps1 -Action inspect -ProcessId $targetProcessId
.\tools\Invoke-DocViewUi.ps1 -Action screenshot -ProcessId $targetProcessId `
    -OutputPath "$env:TEMP\docview-checkpoint-01.png"
.\tools\Invoke-DocViewUi.ps1 -Action invoke -ProcessId $targetProcessId -AutomationId 'Apply'
.\tools\Invoke-DocViewUi.ps1 -Action set-text -ProcessId $targetProcessId -AutomationId 'Input' -Text 'synthetic input'
.\tools\Invoke-DocViewUi.ps1 -Action key -ProcessId $targetProcessId -Key 'CTRL+A'
.\tools\Invoke-DocViewUi.ps1 -Action click -ProcessId $targetProcessId -X 100 -Y 160
.\tools\Invoke-DocViewUi.ps1 -Action drag -ProcessId $targetProcessId -X 100 -Y 160 -EndX 220 -EndY 160
```

`Apply`/`Input` are probe IDs, not implemented DocView commands. Inspect actual
controls before acting. A selector must resolve uniquely. `move`, `focus`,
`-Name`, `-WindowHandle` and `-TimeoutSeconds` are also supported. See the
[tool project contract](DocView.UiAutomation/README.md) for scope, ownership,
timeouts, coordinate/DPI semantics, privacy and screenshot limitations.

For each application scenario record its expected result, tested baseline/build,
important actions, screenshot checkpoints, outcome and unexpected dialogs. Keep
execution logs and screenshots in `%TEMP%` unless the user asks to commit them.

## Schema import

`Import-DocViewSchemas.ps1` is a one-time, user-approved partial import utility,
not a production persistence provider or an automatic migration. It uses Windows
authentication to localhost, ScriptDom installed with SSMS 22, manifest/hash
validation, per-batch transactions and bounded dependency retries. It refuses
to run if any of the three target databases already exists. Current databases
have already been imported; do not rerun as a repair or enable CLR/security
objects automatically. See [the import report](../docs/database-import-result.md).

The repeatable guard check requires the three existing stand databases, verifies
checksum rejection and existing-database rejection, and does not import data:

```powershell
.\tools\Test-DocViewSchemaImportGuards.ps1 `
    -SchemaDirectory 'C:\Users\Nick\Documents\DocView-Database-Schema-Tools_Token\DbSchemas'
```
