# Exact additive integration handoff — B-NATIVE-CONTRACTS-FAX-08

Scope: accepted common baseline `bd56399b5ae19471bdf5305dbc56835c324471af` / branch task base `b076a98120c8fceefc8ef4b8b77185e30634d799`. Program/MainWindow/DocumentWindow/FeatureEntryPoints/common settings/SQL/logging/resources remain A-owned and were not edited. Do not import moving A refs. Coordinator merges the final exact B product pin.

## DS_person and optional DS_user injection

Resolve connections with the existing shared resolver, independently per key (HKCU SOFTWARE/Kesco before same-key environment only when absent). Do not log the values. Borrow the existing diagnosed DS_person `IDatabaseExecutor`:

```csharp
var recipients = personsExecutor is null ? null
    : new FaxRecipientService(new SqlFaxRecipientReader(personsExecutor),
        inventoryExecutor is null || confirmedWorkstationName is null ? null
        : new SqlFaxDialNumberResolver(inventoryExecutor, capturedActorId, confirmedWorkstationName));
```

`confirmedWorkstationName` must be the legacy actual terminal-client name for an RDP session, or computer name locally, captured by existing startup/workstation infrastructure; do not substitute RDP server hostname if client lookup failed. The second resolver is a **dial-number** function adapter on DS_user, not a database connection resolver. It preserves original VarChar parameters using Dapper DbString. International `+digits` directory numbers need no DS_user call.

Missing/invalid/inaccessible DS_person: supply null recipients; disable only the contact choice. Shared executor diagnoses SQL failures and its existing session admission/UI remains in force. Do not add an alternate DS_doc contact query, cache, contact writer, schema probe or logger.

## Native desktop hook

`NativeFaxDesktop.CreateAsync` appends only optional baseline-safe arguments:

```csharp
// Existing arguments and preferences stay exactly as before.
..., IFaxPreferenceStore? preferences = null,
FaxRecipientService? recipients = null,
NativeFaxDesktopSendPorts? sendPorts = null, string? language = null)
```

The read-only recipient chooser is available with recipients alone. Current default native telephony remains disabled. For a separately authorized, actual native source/audit/send contract:

```csharp
new NativeFaxDesktopSendPorts(
    IFaxOperatorRights actualDistinctSendRights,
    IFaxSendPreparation actualHeldSourceAndOriginalAudit,
    IFaxSender actualSender);
```

No native preparation producer is fabricated: baseline has the interface and legacy sender, but its only preparation implementation is the **explicit simulator**. Supply confirmed source-backed ports when that contract is established; never pass the simulator into native composition. Rights adapter adds only Send to the original read/save/mail/property envelope and disables Send on unavailable native dependency; it does not replace unrelated rights.

`SqlLegacyFaxSender(INonQueryDatabaseExecutor documents, int actorId, bool enabled = false)` stays default disabled. Original master.sp_SendFax definition/job-correlation/status/cancel contract was not available on the local stand. Enabling real dialing requires the deferred environment's approved endpoint/destination/source preparation/authority. Even original RPC normal status has no correlated job ID, so existing adapter returns Unknown rather than claiming Accepted/Delivered. Archive image ID/server Temp basename/document image Code must come from original prepared source, never fax folder ID/filename inference.

## Independently captured factory

The B-owned `FaxFeatureFactory.Create` signature now appends:

```csharp
..., IExternalListProfileStore? profiles = null,
FaxRecipientService? recipients = null, string? language = null)
```

It creates the existing DeliveryCoordinator with its supplied existing private journal, FaxSendWorkflow with supplied preparation/sender/directory service, actual FaxWindow and owned recipient callback. No moving workspace state is captured by the callback; actor comes from the original folder request and destination is selected/confirmed for the exact row. It is an independent smoke entry with controlled source/sender/store ports and the actual SQL reader behind a recording executor, tested in `tools/validation/native-contracts-fax-8h/FaxProof`.

Optional recipients=null preserves baseline simulation/free-number contract; a non-null service **requires** an explicit valid directory capture. DirectoryRecipient-bearing requests without their service refuse. Factory never turns on `SqlLegacyFaxSender.enabled` or performs a send itself.

## Owner, drain, availability and recovery

DS_person/DS_user executors, rights/preparation/sender ports are borrowed; startup owns their lifetime. Factory/native desktop owns the DeliveryCoordinator and each returned prepared owner until sender finishes; close drains it before releasing parent services. Chooser owns its LatestOperation search/confirmation slots and closes through Dispatcher after both drain. Cancellation returns null and zero dispatch; late results cannot update a closed view. All reads have the diagnosed executor's finite deadlines.

Send capture: operation intent GUID, actor, fax ID/version, contact ID/person/link/type/category/name/note/original number, resolved dial number and subject. No mutable preference/filter/selection is consulted after submission. A directory reread occurs before source preparation and again just before sender; original fax/source authorization remains separate. Lost reply stays fenced Unknown with status-only reconciliation; no automatic source staging/send replay. Prepared bytes use the existing streamed/held artifact source; this package never reads a full fax into RAM.

Recovery fix: new Aborted image-deletion/archive-mutation captures protect their exact refusal issue in the existing DPAPI journal envelope. Reopened Aborted stays Rejected without dispatch. Older Aborted envelopes without an issue stay Rejected with CapabilityUnavailable, without inventing a lost reason. Accepted/DispatchIntent/uncertain captures remain Unknown; mismatched actor/request cannot reuse a receipt. Journal schema/procedure/queue unchanged.

`NativeImageDeletionBoundary` also implements additive `IDocumentImageDeletionRecoveryOutcomeReader.ReadImageDeletionOutcomeAsync(DocumentReadContext origin, Guid operationId, int documentId, int imageId, CancellationToken token)`. The existing `DocumentImageDeletionService.RecoverAsync` uses it automatically to preserve Aborted at the actual recovery view. Other providers keep their receipt-only fallback without a required new method. The native reader checks every retained identity; it performs no fresh mutation check, reservation, deletion or current-absence inference. The view shows the known pre-dispatch refusal and requires fresh data for a new action. Existing desktop composition requires no change for this fix.

## Shared localization handoff

New captions call only `UiTextCatalog.Translate`, with its normal source-Russian fallback. Exact new RU→EN/ET values are in [fax-recipient-captions.json](fax-recipient-captions.json). A should add these to the existing shared resource/catalog; B did not create another engine or edit A-owned localization. Before that handoff is applied, missing English/Estonian captions honestly remain Russian. Shared startup can pass its captured operator language to both the optional NativeFaxDesktop argument and FaxFeatureFactory overload; null preserves baseline language behavior.

Owned automation entries: `B18.Recipient.Choose`, `.Window`, `.Prefix`, `.Search`, `.Rows`, `.Previous`, `.Next`, `.Confirm`, `.Cancel`, `.Status`. Main fax entries remain B18.Send/Reconcile/Save/Mail. Exact no-effect smoke: choose→search→highlight→cancel; positive controlled smoke: confirm→send→Unknown→repeat no second effect→close with zero owned windows. No mail/fax/browser/device endpoint, DB write or physical print is required for these proofs.
