# Desktop integration — source-only runbook

Run the existing `DocView.exe` under the intended operator, from any working directory. This task does not produce a new ZIP, self-contained publication or installed driver. A developer build with `DocViewSkipPublishedWorkers=true` can deliberately omit staged worker executables; preflight reports that fact without installing them.

`tools/validation/desktop-integration-8h/Get-DesktopPreflight.ps1` resolves its repository root from its own path, reads only current-user configuration presence/type, and checks existing app/worker files. It opens no SQL connection, report URL, printer, WMI or Accounting endpoint and prints no connection strings. Test it from a private unrelated cwd.

SQL server selection remains in each original `DS_user`, `DS_doc`, `DS_person`, `DS_buh` connection string under **HKCU SOFTWARE/Kesco**. Only a missing registry key permits its same-key environment fallback. Registry expansion, explicit TLS values, workstation/IP and SQL2008R2 patterns stay with the existing resolver/executor. `DS_buh` is unavailable and is not probed or retried. Default certificate trust stays in the existing resolver; no new connection-string rewrite was added.

Electronic form printing reads the original Documents `URLs.URL` row with `КодURL=12` only after an explicit Print click. Allowed report origin comes from that configured HTTP(S) URL; a missing/invalid endpoint or unsupported HTML template has a named disabled chooser state. No environment alias, guessed server, startup network probe or HTML fallback was added. Real report-server/authentication acceptance remains USER_DEFERRED; controlled SOAP and native GDI/TIFF worker evidence is separate.

The printer is captured from confirmed `PersonPrinter` or the existing explicit `DOCVIEW_NATIVE_PRINTER` fallback. Physical submission requires the existing `DOCVIEW_NATIVE_PRINT_ENABLED=1`; UDC additionally uses `DOCVIEW_NATIVE_UDC_ENABLED=1`. This package's proofs do not spool, configure UDC or send messages. A form print request borrows the prepared rendition, uses Original scale and actual margins, and does not set `request.Form` or invent an archive image.

Native delete/merge commands capture selection before asynchronous reads. Copy chooses destination by displayed document ID/name, captures the source editor/revision/selected pages and freezes main and already-owned child input until its existing native workflow finishes. Its native port still performs independent fresh authority checks. The source draft is not checkpointed or discarded by copy. In-place overwrite/previous printed/remainder remain under ADR0007.

Recovery accepts the exact operation GUID and kind. Invalid GUID, denied actor, missing/unrestorable entry and corrupt entry have distinct safe UI categories. Historical recovery has no current-selection authority, enumerates no arbitrary files and never repeats a write. Backend distinctions finer than its published issue codes must be exposed by the journal owner rather than guessed by the desktop.

Message settings and the signer chooser share one confirmed Documents `MessageOnEndSign` owner. An explicit final/annul choice persists independently before a signature intent; primary/cancel do not persist the chooser preference. Optional post-commit messaging opens a composer without an automatic send. The historical local JSON store remains on disk and is not migrated, imported or overwritten.

Each proof uses a new private TEMP directory, a unique Local mutex, finite owned job supervision, source/binary pins and finally release. Build and runtime cases using the same output must run sequentially. Close/join the owned runtime before rebuilding; do not clean another agent's files or processes.
