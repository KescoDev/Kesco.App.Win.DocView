# Isolated Ctrl+W menu check (A61)

```powershell
& .\tools\validation\ctrlw-menu-61\Invoke-Probe.ps1
```

Builds Native Release and starts one supervised WPF probe with a 55-second deadline.
The probe opens the actual main window and two independent document viewers through
the production Ctrl+W/equivalent command routes. Metadata, renderer and external
feature factories are synthetic; logging uses NullLogger. It does not start an
image worker, browser, SQL connection, SMTP transport or production outbox.

`result.json` contains individual assertions and `same-document-menu.json` compares
main/independent action availability for one document. Artifacts go to a new
`%TEMP%\docview-ctrlw61-*` directory. `-SkipBuild` reuses an already built probe.
Only the exact process started by this invocation can be terminated on timeout.
All owned windows are closed before a successful result; no shared stand guard is held.

Print/mail/delete/scanner checks validate captured factory arguments and ownership,
not production delivery or business writes. F6/F7 dispatch uses synthetic command
handlers; the real properties/message workflows are outside this probe's live gates.
