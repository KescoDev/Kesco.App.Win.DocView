# New mandatory contracts — A typed handoff, revision26 + SOURCE-02

Acknowledged: DB-CONNECTIONS-LEGACY-01 (5ef9d26), LOG-SQL-NOTIFY-01
(5bdde6c), DB-CONNECTIONS-SOURCE-02 (2b9c83b). These extend B19/B20;
they do not transfer B01–B18 consumers or shared Program/MainWindow to A.
Implementation pin and actual test/UI evidence are in the main A audit.

## Independent database configuration

User follow-up09.10.2026 overrides the previous absent-certificate option policy:
**TrustServerCertificate=true by default** when absent in a particular DS_*.
An explicit true/false still wins; Encrypt, authentication and other independent
options remain unchanged. DIV165 records the change before implementation.
Windows REG_SZ and REG_EXPAND_SZ are both valid strings; standard registry reading
expands the latter. Other registry types/empty/invalid/access failures still fail,
without environment fallback. Current Kesco DS_* values are never rewritten.
Three real stand connections (DS_user/doc/person) have read-only SELECT1 evidence;
DS_buh is confirmed unavailable by the user and is not a mandatory stand success.

`DocView.DataAccess.LegacyDatabaseConnections.Resolve()` reads four keys independently:
Users→DS_user, Documents→DS_doc, Persons→DS_person, Accounting→DS_buh.
`Resolve(role)` permits optional consumers to resolve just their required role.
`ILegacyDatabaseConfigurationSource` is a read-only registry/environment port for
portable regression; Windows adapter uses current-user SOFTWARE Kesco, never HKLM
or persistent/user/system environment reads. No writes. Registry value absence
alone permits same-name inherited process environment. Existing empty/invalid/type
or access failure throws `DatabaseConfigurationException(Key, Code)` without raw
value/parser inner exception. No DS_errors/DS_fax/DS_master or DOCVIEW_SQL_* aliases.

Each `LegacyDatabaseConnection` exposes only Role/Key/Source/Configured, safe
ToString and `CreateExecutor(logger, readOnlyMetadataProbe:false)`. The value is
private; no JSON DTO containing credentials. Executors open nothing at construction.
Independent server/catalog/auth/TLS/options survive resolution. Existing supplied
Application Name wins; absence adds DocView. Document product executor alone
retains original TestConnection/wsid. Read-only metadata opts out of TestConnection
and has a5s command budget; product command timeout is explicit1–120s or25s when
unspecified. Invalid/infinite command timeout fails safely instead of silent rewrite.

Compatibility `SqlStandConfiguration.CreateExecutor` now resolves DS_doc;
`CreateAccountingExecutor` resolves DS_buh and returns null only on absence.
There is no localhost/catalog/auth fallback. B must replace the former shared
executor routing in shared composition with explicit roles **after checking actual
legacy caller context**. Do not rewrite original cross-database statements or
route a3-part SQL query to another role merely because a table belongs there.
Users/language, documents, persons and accounting consumer coverage remains B's
explicit source/runtime table; this handoff is configuration/factory evidence,
not proof of integration. Native SQL writes were not used to test this resolver.

Preflight source uses this resolver and reports key/source, never values. Current
package templates/README/runbook use DS_* full placeholders. The sealed bb2640f/
4fdb22f packages predate these requirements; further publication USER_DEFERRED,
no new package has been built or advertised as domain-compliant.

## One run-owned SQL diagnostic mechanism

Portable Application `ISqlDiagnosticPublisher.Publish(SqlDiagnostic)` admits a
stable DatabaseKey, Connection/Execution/Timeout kind, operation identifier,
command type, provider type/number/state/severity/HResult and diagnostic reason.
Operation is a stable name, never SQL text/parameter data. Voluntary cancellation
is not a SQL failure. Producer retains original throw/Unknown/recovery semantics.

Create one session with `SqlDiagnosticLogging.CreateSession(commonLogger,
DocViewLoggingOptions)` before constructing executors. Pass **the same** publisher
into all B-owned SQL boundaries/background adapters. Do not construct a new
session per executor, feature, window or retry. The session uses monotonic30s,
thread-safe admission, a bounded4096-key memory-only cache, hashed protected
reason and distinct database/kind/operation/provider fields. No random operationID
or stack instance. Active keys are never evicted; saturation suppresses new keys
and exposes count. First/new-after30s is admitted;5/29/31s repeat suppressed;
no replay timer. One admitted log before sinks; optional UI signal uses same event.
Close notification does not reset cooldown. Delivery failures are counted, never
throw/retry original SQL. Dispose cancels future publication and clears state.

B must publish exactly once at the actual SQL boundary, classify open vs execute
vs timeout, include useful provider reason, and remove duplicate outer SQL error
logs. Existing executors on this A source still use the old publication path;
**real product notifications are not claimed connected**. Ordinary operation
start/end logs may remain but must not reproduce suppressed SQL reason.

WPF `SqlErrorNotificationPresenter(owner, session, localeFunc)` is owned by the
real main composition, created/disposed on that owner's Dispatcher. A supports
owned nonmodal window, visible protected reason/code/key, RU/EN/ET heading and
close button,64 pending items, one updated visible notification, no MessageBox,
no foreign HWND/input. The B caller disposes before shared desktop teardown;
owner Closed also detaches and aborts queued delivery. Portable mode tests and
synthetic supervised WPF proof are separate from the B product integration gate.

## Logging settings and retained artifacts

Defaults: Logging.DisableAnonymization=true, Logging.RetentionDays=3 (hard1–3),
SqlErrors.ShowNotifications=true. Independent env overrides:
DOCVIEW_LOG_DISABLE_ANONYMIZATION, DOCVIEW_LOG_RETENTION_DAYS,
DOCVIEW_SQL_SHOW_NOTIFICATIONS (true/false,1–3). Existing level/directory/console
CLI remains; no new conflicting CLI parser in B-owned StartupCommandLine.
JSON→environment follows existing immutable startup loading. No live reload.

Readable mode bypasses common classified erasure and the former generic field
blacklist; bounded primitive diagnostic values, protected exception message and
paths/names are visible. Anonymized mode retains existing classified/closed-field
policy. Password/token/private-key/connection-string and document/SQL-parameter
payload protections remain unconditional. Never serialize arbitrary objects.
All file/console/email snapshots share this final policy; external email stays OFF.

Files: local event-date / unique run GUID / docview[-part].jsonl, shared:false.
Queue timestamp retains original date across midnight. Startup/date/size-trigger
cleanup acts only on marked day/run folders and recognized log parts; unknown,
unmarked and reparse content is preserved. Max today+two preceding local days,
plus72h file-age bound; locked/ACL failures increment observable sink counters.
Legacy marker-owned shared journal cleanup is migration only; new runs never
append there. ApplicationInstanceId is freshly generated for every provider/run,
independent of PID, and propagated to log metadata.
