> **Нормативное обновление09.10.2026 17:43 МСК:** [LOG-SQL-NOTIFY-01](../logging-sql-notification-requirements.md). Новые defaults: Logging.DisableAnonymization=true; SqlErrors.ShowNotifications=true; retention<=3дня; date/run logs; одинаковая SQL-ошибка1show/1log за30секунд. Ниже сохранено описание прежней реализации, если оно противоречит этому обновлению (14дней/sharedfile/безусловнаяredaction), его необходимо исправить в коде. Публикация этих требований сама по себе не доказывает реализацию.

<!-- Detailed instructions extracted from AGENTS.md. Read only for the current task. Current root AGENTS.md and latest user decisions override historical wording below. Repository paths in code spans remain relative to the checkout root. -->

## Logging and observability in the application

Detailed operational logging is a design requirement.

User requirement (2026-10-02): all newly migrated logic must participate in the
common DocView logging engine. Inject standard `ILogger<T>`/`ILogger` through
composition into migrated use cases, controllers, persistence and integration
adapters. Record meaningful operation boundaries, outcomes, elapsed time,
cancellation and errors; propagate correlation through scopes across layers.
Do not create independent log files, static/global loggers or a separate logging
pipeline for each feature. Isolated worker processes report safe diagnostics to
their owning adapter, which uses the same engine. Pure Domain rules remain free
of logging dependencies; their owning Application workflow records the operation.
Logging integration and relevant failure/privacy validation are part of the
feature's migration acceptance. Configuration, lifecycle and collection contract:
[Common logging engine](../logging.md).

Production requirement (2026-10-02): the common engine must optionally send
formatted HTML error reports with the complete call stack/exception chain to
configured support mailboxes. Use standard SMTP/TLS and an asynchronous bounded
notification queue with duplicate suppression and rate limits. Default mail
threshold is Error/Critical; application production default is Information,
with Warning for noisy system categories. Enable mail only in an explicitly
configured Production environment; keep it disabled on the stand. SMTP passwords
belong only in environment/secret configuration. Email failures must remain in
the local common journal, without blocking UI or recursively sending errors.
HTML-encode all report data and preserve the privacy rules: stack frames are
authorized, credentials, document bodies and raw SQL/connection strings are not.
Do not send real test mail without an explicitly authorized destination.

Use structured logging with at least:

- Debug;
- Information;
- Warning;
- Error;
- Critical where appropriate.

Prefer standard .NET logging abstractions so concrete sinks can be changed.

Important operations should include:

- operation/correlation ID;
- start/end;
- elapsed time;
- outcome;
- relevant non-sensitive IDs;
- thread/task context where useful;
- dependency/provider;
- retry/attempt information;
- cancellation;
- exception chain.

Long-running operations must have timing information.

Warnings should identify degraded behavior, retries, fallback paths and
recoverable inconsistencies.

Debug logs may contain detailed development diagnostics but must still respect
privacy/security rules.

Do not log:

- passwords;
- tokens;
- raw connection strings;
- Authorization headers;
- document contents;
- email/message bodies unless explicitly approved;
- unnecessary personal data.

Logging itself must not be allowed to block critical application paths
indefinitely or replace the original exception.

## Codex progress reporting

User clarification (2026-10-02): standard logging levels belong to the DocView
application loggers, not to Codex's conversational messages. Do not prefix progress
updates with INFO, DEBUG, WARNING or similar logging labels. The structured
application logging requirements in the preceding section remain mandatory.

During autonomous work, report progress in plain language: meaningful findings,
implementation decisions, completed builds/tests and what remains to validate.
Clearly explain relevant environmental limitations, simulator use, compatibility
uncertainty and unavailable integrations. Include investigation details or timing
evidence when they help the user assess a finding; avoid transient execution noise.

Do not commit transient Codex execution logs unless the user explicitly asks.

Final task summaries must clearly distinguish:

- verified;
- inferred;
- simulated;
- untested.

## Windows test-machine permissions and UI automation

Codex may run on a dedicated Windows test VM with elevated privileges.

On that test stand, Codex is allowed to use GUI automation when needed for
development and validation.

Allowed capabilities include:

- capture screenshots of the application window;
- capture screenshots of relevant test dialogs/windows;
- move the mouse;
- click UI controls;
- perform drag/drop where required;
- type keyboard input;
- activate/minimize/restore windows;
- inspect UI Automation properties;
- repeat scripted UI scenarios.

Prefer Windows UI Automation or another deterministic automation mechanism when
available.

Mouse-coordinate automation is acceptable when a stable semantic automation
path is unavailable, but it must be logged and treated as less robust.

For each automated GUI scenario, record:

- scenario name;
- expected result;
- important actions;
- screenshot checkpoints;
- success/failure;
- unexpected dialogs or state.

Screenshots and transient automation artifacts should not be committed unless
explicitly requested.

Do not interact with unrelated user applications or data outside the dedicated
test scope.

For destructive system-wide operations, credential changes, firewall changes,
driver installation/removal or similar machine-wide changes, explain the action
and ask the user unless the task explicitly authorized it.
