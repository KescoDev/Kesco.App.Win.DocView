# Registry SMTP and legacy error admission — B60, 2026-10-14

User scope: real registry connector, no real email testing on this stand; inspect error classes and preserve anti-spam behavior. No UI, SQL writes, publication or integration edits.

## Source evidence

Source root: `C:\docView_migration\docView_old`.

- `Kesco.App.Win.DocView/AppEnvironment.cs:1071`: default `Options.Root()`, `SmtpServer`, `Email_support`; no `DocView` registry subfolder.
- `Kesco.Lib.Win.Options/OptionCollection.cs:191`: HKCU root `Software\Kesco`.
- `Kesco.Lib.Win.Log/LogModule.cs:137`: `WriteEx` admission and cache; `:265` exception-chain mail flags; `:874` external classification; `Priority.cs` SQL/socket codes and HRESULTs.
- `LogModule.cs:759`: SMTP client, default port 25, no TLS or explicit authentication; support address is both sender and recipient; HTML UTF-8 letter.
- `Kesco.Lib.Win.Data/Env.cs:47–81`: handled failures also reach `Logger.WriteEx`, including database exceptions and external LogicalException. Other producers include document decode/text processing, print, save, command handling, dialog operations. Legacy has no whitelist limited to UnhandledException or PageCountMismatch.

## Error classes

| Class / condition | Legacy behavior |
| --- | --- |
| Ordinary `Exception`, `InvalidOperationException`, decode/format/IO/COM errors | Eligible when explicitly published through `WriteEx`, including handled exceptions |
| `SqlException` | Eligible except standalone severity/Class 12; ordinary wrapper or mail-enabled DetailedException can enable a chain |
| `DetailedException` | Explicit `SendMail`; chain permissions combine, ordinary wrappers can enable mail |
| `LogicalException` | Eligible; respects explicit priority |
| ExternalError / Alarm | Suppressed when desktop workstation domain name is empty |
| SQL connection/timeout/auth/access/deadlock/log-full codes listed in `Priority.cs` | Classified ExternalError |
| FileNotFoundException, DirectoryNotFoundException; unauthorized/not-supported/timeout HRESULTs | Classified ExternalError |
| SocketException 10054/11001/10061/10065/10060; WebException network failure or HTTP 5xx | Classified ExternalError |
| COM server-not-operational; IO network-not-reached; selected provider/hardware/router/trust messages | Classified ExternalError |

Current port keeps common logging Error/Critical admission; ordinary informational and warning records stay local. SQL diagnostic event 1095 carries original numeric Severity without raw SqlException and suppresses 12. `ISqlDiagnosticFailure.SqlDiagnosticPublished` already prevents wrapper re-mail. Known legacy DetailedException/LogicalException types can retain their flags; migrated producers can explicitly implement `ILegacyErrorMailIntent60`. Legacy-only SOAP ReportingService types are not present in .NET 10 DocView. Protected mail formatting continues to omit raw exception messages, credentials, document contents and SQL text. External classification reads messages transiently and never publishes them.

Archive PageCountMismatch / file-size mismatch remains a separate mandatory durable notice: normal image opening, no dialog, no database update. Its user-authorized mandatory delivery does not depend on external-error classification.

## Anti-spam and transport

Common queue now uses legacy 20-minute cache and case-insensitive host/user/function/subject identity. Legacy reads Computer for both host and user; this is retained. Event IDs and body values do not create a new identity. Cache reservation precedes SMTP attempt, so failures do not cause repeated mail. Existing extra bound of three new common reports/minute remains. No mail is generated for SMTP failure warnings.

Registry fallback is connected to both common logger and default archive renderer. Explicit validated JSON SMTP configuration, when present, keeps its existing precedence; no JSON enable flag or Production environment flag is needed for the legacy registry fallback. Settings are read without creating/modifying registry keys. Common logger captures settings at startup; archive consumer reads current settings when an item is offered or during startup replay.

Archive records move atomically PendingConnector → Sending → Sent after SMTP acknowledgement. Ambiguous failures move to Failed/DeliveryUnconfirmed and never automatically retry. Pending notices without settings remain durable for a later configured launch. Startup scans at most 128 unclaimed records; Sending/Sent/Failed are not replayed. Queue capacity is 16. Archive notification persistence is off Dispatcher, SMTP runs on its owned single background consumer, deadline 10 seconds, shutdown drain 3 seconds. The renderer owns only its default outbox; injected outbox ownership remains with the caller.

## Validation

Fake transports only; no registry writes, SMTP server connections or real mail. **46 focused tests passed** in Native Release, covering eligibility/domain conditions, registry-value validation, acknowledged delivery, ambiguous failure without replay, pending storage, repeat identity, 20-minute failed-attempt cache, safe HTML, queue deadline and renderer mismatch opening. TRX: `artifacts/mail-connector-60/mail-connector-60.trx`. WPF Native Release build passed with zero errors and one existing LegacyOwnerWindow nullable warning. Debug Native build encountered missing `zlibstatic.lib`; Release uses the working Native configuration.

No distribution published. Existing mail-storage-failure handoff remains valid; these changes add the actual connector and generic eligibility policy and require coordinator integration review.
