# A-RUNTIME-SETTINGS-07 integration handoff

Agent A's exact product pin and evidence are in the final audit report. No moving B
ref was imported. The coordinator integrates both immutable packages and validates
their affected seams. This handoff does not authorize new publication/domain runs.

## Backward-compatible contracts

- `RuntimeDatabaseRoles.Create(logger, diagnostics, source?)` creates independent
  Documents/Users executors and deferred `IDatabaseExecutor` Persons/Accounting ports.
  It opens no connection. Optional role errors stay with their actual consumers.
- `LegacyDatabaseConnection.CreateExecutor(..., diagnostics: session)` borrows the
  composition's one SQL session. Only product Documents retains legacy workstation
  discovery/WSID; read-only metadata probes have no workstation/settings effects.
- Existing executor method signatures, exception kinds, Unknown/dispatch/observed
  output contracts remain intact. Additive `ISqlDiagnosticFailure.SqlDiagnosticPublished`
  suppresses only fully diagnosed SQL outer error chains in the common logger.
  Mixed aggregates retain ordinary errors. Providers without a publisher retain logs.
- Program owns one `SqlDiagnosticSession` before producer creation and drains it with
  the logger after main/child/services. No second resolver/logger/throttler is needed.
- Existing `SqlOperatorLanguageStore` aggregate splits Users language from Documents
  Message/Fax/Workflow settings. Existing provider SQL/write targets are unchanged.
- `CheckSimilarLaunch` gains optional person IDs/mode/ReturnElectronicForm fields;
  old constructors/wire packets remain valid. The existing original similar RPC is
  reused by `SqlLegacySimilarLaunchReader`, without borrowing a property editor.

## B consumer integration

`IMessagePreferenceStore.ReadAsync` / `MessageSettingsViewModel.Current` contain the
original `MessageOnEndSign`. B's signature owner should capture that confirmed value
before opening its existing signing workflow; uncertain reads require explicit reload.
Do not migrate or silently override the separate signature chooser local preference.
The main messages settings editor exposes only consumers currently connected in A.
Once B supplies the exact signature seam, the coordinator can wire its editable control.

Program already configures the **existing** native-save follow-up factory with
`ConfigurePersonalMessages(main.LocalDisplayPreferences.Current.Layout.PersonMessage)`
and `main.CreateConfiguredMailingList()`. B's save receipt/recovery/business classes
were not edited. Preserve these confirmed captures during the combined composition.

Persons is a real independent deferred port, but the accepted product has no native
fax-recipient editor to consume it. That editor and approved fax device/recipient
scenario remain a named integration/external gate; do not substitute Documents.
DS_buh is unavailable by user instruction and was not connected/retried.

## Runtime/UI fixes to retain

Non-Work selection uses the existing shared media order gate; stale/cancelled first
phases cannot start the second. SharedFoldersViewModel now clears only inactive visual
selection and prevents notification refresh from reselecting an inactive shared node.
Its remembered folder/read snapshot and provider calls remain intact. The actual
Shared -> owner -> Work -> Catalog proof and independent main/child page proof passed.

Startup uses actual splash first paint before asynchronous configuration, explicit
application lifetime, and main ContentRendered readiness. Startup cancellation also
closes/joins an already constructed main window. Forwarding and protocol workers
return before ordinary UI composition; UDC retains its original exclusive admission.

Legacy callbacks validate the receiving HWND PID/birth/SID/session or explicitly
configured web origin before showing a chooser. One bounded callback attempt, Unknown
without retry, final authorization/membership check, explicit user selection/New/Cancel.
`DOCVIEW_LAUNCH_CALLBACK_ALLOWED_ORIGINS` is separate from browser origins; empty refuses
web callbacks. PrintDocs and force-replicate source no-ops stay no-ops.

Do not reuse historical sealed package PASS for this changed source. Main apphost is
DocView.exe; historical GUI wrapper admission requires its exact old/new receipt name,
byte length and runtime contract. No ZIP was produced or overwritten by this task.
