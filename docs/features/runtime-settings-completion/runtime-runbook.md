# Runtime/settings source runbook

Use the intended Windows operator. Each exact DS_user/DS_doc/DS_person/DS_buh value is
resolved independently: HKCU SOFTWARE/Kesco first, same-key environment only on absence.
Registry invalid/type/access errors never fall through. Do not paste values into evidence.
Absent TrustServerCertificate defaults to true; explicit TLS values are preserved.

Developer builds are allowed; new publication and real domain deployment remain
USER_DEFERRED. [Domain runbook](../../deployment/test-domain-runbook.md) describes the
future reviewed package. Existing ZIPs retain their historical source identity.

The main apphost is `src/DocView.Presentation.Wpf/bin/Release/net10.0-windows/DocView.exe`.
Keep its DLLs/helpers together; configuration is based on executable directory, not cwd.
Use private absolute `--log-directory`; `--full-page-cache false` is the task baseline.
`--log-level`, `--debug-console` and SQL UI settings remain separate switches. Logs are
partitioned by event-local date/run GUID, retained at most3days. Diagnostic text is
readable by default; authentication secrets remain protected. SqlErrors.ShowNotifications
defaults ON; OFF suppresses only UI, not logs. A repeated fingerprint is admitted once
per30 monotonic seconds; dismissal never clears admission and there is no timer replay.

For source-only checks use fresh private TEMP directories and exact executable hashes:

```powershell
$evidence = Join-Path $env:TEMP ('DocView-Runtime07-' + [guid]::NewGuid().ToString('N'))
& tools/validation/runtime-settings-completion/Invoke-RuntimeSettingsProof.ps1 `
  -Case Build -ArtifactDirectory $evidence
```

The same wrapper supports ActualEntry/Error/Cancel/Forward/Legacy/Callback/Notifications/
Readiness, StartupJoin, Producer, NativeSql, Callback and ColdWorker. Every non-build
case requires `-ExpectedProofSha256` from the reviewed compiled proof. Actual GUI uses
only owned PID/HWNDs and explicit demo fixtures; NativeSql performs controlled read-only
provider faults against available DS_doc/user/person, never accounting or workstation
discovery. StartupJoin is explicitly a synthetic window fixture invoking compiled
bootstrap code. ActualForward uses a private byte copy solely for entry admission,
with a controlled owned resident queue, and performs no SQL or package publication.

The deployment probe is built separately with existing `Invoke-ScopedCommand.ps1
-Case Build -BuildTarget DeploymentProbe`. For source read-only role checks use
`Invoke-RolePreflight.ps1 -ExpectedProbeSha256 <reviewed hash> -ArtifactDirectory <new TEMP>
-ProbeSql`. It reports safe key/provenance, Users SID mapping, Documents catalogue/version
and optional Persons SELECT1. It never connects Accounting, runs WSID/TestConnection,
initializes settings, performs business writes or claims ordinary-rights/SQL2008R2 acceptance.

All wrappers use unique Local mutexes and finite owned-job supervision. Always inspect
harness-result.json and invocation-release.json: owned whole tree/pipes drained, mutex
returned. Failed proof evidence is retained, not deleted or relabelled as passing.
Do not kill foreign processes or clean another invocation's files.

Real mail/UDC/print/fax/scanner/browser callback endpoints require specified approved
devices/accounts/origins. No endpoint or credential is inferred from this runbook.
