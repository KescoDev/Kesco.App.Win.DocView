# Explicit ordinary NativeMain — additive API v1

`TargetKind` defaults to `Fixture`. Only explicit `NativeMain` enables this branch;
it reuses the exact suspended-create/job-before-resume lifecycle, with no product
references/private callbacks. Root executes only after medium source review.

Keep existing request fields `SchemaVersion`, `FixtureExecutable`, `FixtureSha256`,
`Arguments`, `OutputDirectory`, `DeadlineSeconds`. Add:

```json
{
  "TargetKind": "NativeMain",
  "NativePreflightFile": "C:\\Dev\\StandRecovery-2026-10-28\\<case>\\preflight.json",
  "NativePreflightSha256": "<exact hash>",
  "BundleManifestFile": "C:\\Dev\\StandRecovery-2026-10-28\\<case>\\bundle.json",
  "BundleManifestSha256": "<exact hash>",
  "PrimaryUiBindingFile": "C:\\Dev\\StandRecovery-2026-10-28\\<case>\\primary-ui.json"
}
```

Accepted native image is exact repository
`src/DocView.Presentation.Wpf/bin/tiff/Native/Release/net10.0-windows[/win-x64]/DocView.exe`,
or `DocView.exe` in a root-owned StandRecovery directory named `native-main-bundle`.
No other product/protected location is accepted. Reparse ancestors are refused.
The pinned bundle manifest is:

```json
{
  "SchemaVersion": 1,
  "Purpose": "A66_NATIVE_MAIN_BUNDLE",
  "BundleRoot": "<exact directory containing approved DocView.exe>",
  "Backend": "Native",
  "Files": [{"Path":"<relative contained file>","Sha256":"<exact hash>"}]
}
```

Files must exactly inventory the complete bundle, including main apphost/managed
assembly/appsettings and ImagingWorker, browser workers and dependencies. Reparse
directories are checked before descent. Root freezes the actual final Native
build; this is developer artifact pinning, not distribution publication.

Arguments are exactly:

```json
["--full-page-cache","false","--log-directory","C:\\Dev\\StandRecovery-2026-10-28\\<case>\\logs","--log-level","Information","C:\\Dev\\StandRecovery-2026-10-28\\<case>\\a66-native-source.tif"]
```

The last own TIFF path is optional; if present it must be root-pinned and named
`a66-native-source.tif`, avoiding durable UDC callback-style names. No demo,
synthetic namespace, console, SQL notification, worker, `/exit`, generic legacy
command or settings override is allowed. Environment remains inherited unchanged.

Pinned preflight schema:

```json
{
  "SchemaVersion": 1,
  "Purpose": "A66_NATIVE_MAIN_PREFLIGHT",
  "ObservedUtc": "<actual UTC no more than two minutes old>",
  "UserSid": "<actual current SID>",
  "SessionId": 2,
  "MachineName": "OTR-AGENT-W-DEV",
  "LocalDeveloperConfirmed": true,
  "ActorId": 4,
  "UniqueActorConfirmed": true,
  "ActorMarker": "DOCVIEW-TEST-v1",
  "ArchiveId": 1,
  "ArchiveName": "DOCVIEW-TEST-v1",
  "PathsRootOwnedConfirmed": true,
  "FaxPausedConfirmed": true,
  "ExclusiveSessionConfirmed": true,
  "EwsConfigured": false,
  "ProfileBackupFile": "<absolute QA backup.json>",
  "ProfileBackupSha256": "<hash>",
  "SettingsSha256": "<actual bundle appsettings.json hash>",
  "SourceFixtureFile": "<optional exact a66-native-source.tif>",
  "SourceFixtureSha256": "<optional source hash>"
}
```

The exact fixture literals above follow fresh read-only local stand metadata:
current SID has unique actor4 (`Тестов Администратор`, notes `DOCVIEW-TEST-v1`),
archive1 is named `DOCVIEW-TEST-v1` on OTR-AGENT-W-DEV, with effective local root
`C:\docView_migration\TestArchive\v1`. Earlier DOCVIEWTEST/TestArchive labels were
plan shorthand, not actual DB marker/name values. Only these two exact assertions
were corrected; no database/server data, IDs, SID/session, uniqueness, path,
exclusivity or other safety checks were relaxed. Source review is required before
rebuilding/running tools with the corrected literals.

`FaxPausedConfirmed` is scoped to this QA app entry: exact inherited fax IDs are
unset, `NativeFaxFolder` returns0 and NativeFaxIncoming/Outgoing are false; no fax
command is issued. It does not assert SQL Agent/server-wide fax operational pause.
The preflight retains the original permanent fax-pause boundary without changing
server/services/configuration. Preserve the scope/evidence in the root receipt.

These are **root attestations, not independent SQL/rights proof**. Root first reads
fresh safe DS metadata: exact HKCU keys win over environment. Root verifies local
Developer, unique current-SID actor4 marker, archive1, owned paths, fax pause and
an exclusive session. No SQL/registry/permission/session changes occur here. Actual
application startup can perform approved preliminary discovery and own settings
writes; profile protection is separate and explicit. A65 deferred IDs are unused.

EwsConfigured must reflect actual existing authorized native configuration. When
true, required inherited EWS keys must at least be present; the tool never creates
endpoint/mailbox authority. Missing configuration is kept blocked by NativeEntryDriver.
The known-profile backup is pinned and its current five-file bytes must still
match before launch. No native profile CLI exists; appsettings is pinned in place.

Immediately before CreateProcess and before Resume, read-only enumeration refuses
any other process name starting `DocView` and the exact native SID/session pipe.
Only the newly created suspended root PID is excluded on the second check. The
route hash matches audited `LaunchRouteIdentity` source. No connection, message,
forwarding, foreground grant, existing owner interaction or cleanup is attempted.
Enumeration failures are not masked. These checks cannot reserve the election
route atomically; owner metadata explicitly records that residual race. An
exclusive quiet session and own-PID UI proof remain mandatory. Never log off,
disconnect, transfer session or bypass SingleInstance to make a case run.

`PrimaryUiBindingFile` must initially be absent. NativeEntryDriver Inspect writes
it only after observing actual `DocView.MainWindow` native/UIA identity on the
created PID/start. Runner lifecycle completeness requires this binding as well as
clean root exit and empty naturally drained job. Forwarding/code-zero early exit
without own Main therefore remains incomplete. Root still reviews ordinary
composition screenshots and actual behavioral evidence.

Read boundary: pinned owned bundle/QA/preflight/backup/five known profile files,
process names, pipe names. Write boundary: new QA receipts plus this newly created
job tree. Runner never writes registry/profile/appsettings, grants rights, runs
SQL, sends mail, prints, scans, or publishes. Actual UI operations belong only to
the separately bounded NativeEntryDriver fixed public command set.
