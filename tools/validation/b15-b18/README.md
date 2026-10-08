# B15–B18 independent feature proof

For the review correction package, use the same fresh builds and wrapper with `-ReviewFixes`.
This selects only three actual feature windows: incoming lost-response/reselection/preview/recovery/explicit new import,
print invalid copies/empty printer/correction/Unknown/reconciliation/explicit Reprint, and fax invalid number/preparation
refusal/correction/Unknown/refresh/reconciliation. It does not rerun the original seven-window matrix.
All effects and recovery results are explicitly fake; source-release probes use only the private local fixture.

Run from the A checkout after successful fresh builds:

```powershell
dotnet build tools/validation/b15-b18/GuiProof/DocView.B15B18.GuiProof.csproj -c Release -p:DocViewSkipPublishedWorkers=true -v quiet
dotnet build tools/validation/b15-b18/Supervisor/DocView.B15B18.Supervisor.csproj -c Release -v quiet
$artifact = Join-Path ([IO.Path]::GetTempPath()) ('docview-b15-b18-gui-' + [Guid]::NewGuid().ToString('N'))
& tools/validation/b15-b18/Invoke-DocViewB15B18Proof.ps1 -ArtifactDirectory $artifact
```

Do not launch an old binary after a failed build. The wrapper pins the accepted `438ee53` guard by canonical Git blob, acquires `Local\DocView.AgentAB.StandLease`, performs post-acquire admission and requires actual exits and clean owned/foreign process inventory before release. It does not edit shared guard files or kill foreign processes. B has priority on the stand; busy admission is a recorded failure, not a successful skipped run. Preserve first failures and private evidence.

The independent console supervisor assigns the known child to the existing bounded browser job **before** giving its startup barrier. It permits 60 seconds, owns only its process subtree, drains bounded output and distinguishes native normal exit from forced cleanup. The WPF child uses actual new DocView feature window types, HWNDs and WPF automation button/input events. Scenarios have ten-second limits. A failed/cancelled/unclean process is not a GUI PASS.

Mail accepted-response-lost/explicit reconciliation/cancel, lazy correspondence/body/reconnect, print preview/submission/independent PdfPig open, local incoming readiness/preview/fake import/original retention, and fax late file/properties/fake unknown/resend reconciliation use **synthetic ports**. Source holds/subscriptions and actual window closure are checked. No SQL/archive mutation, production mailbox, printer, scanner, UDC, PDF24 or real telephone call runs. This is not shared MainWindow wiring, native B13/B14 connection, rendered-document fidelity or production acceptance. Return/save/mail capabilities without a supplied bridge remain disabled.

`GuiProof` uses the already selected permissively licensed PdfPig 0.1.16 for an independent synthetic PDF read. `Supervisor` links the existing `BrowserProcessJob.cs` read-only; it does not create another native job implementation. Both projects live in A's allowed tool directory and do not change product dependencies. Raw TRX/logs/screenshots/process ledgers/PDFs remain in private TEMP, never automatically in Git.
