# A-B19-B20-DOMAIN-01 — stopped at user request, scoped coordinator handoff

## Latest authorized correction: production registry SQL connections work

Current product **c71fa52c3226ba23d34d74d31a2f3e3da4d6c683**, tree
**529beb3c7ee3dcb6f88c608b54e2199e9ded7dc9**. The user explicitly authorized
default SQL certificate trust and source correction after the stopped handoff.
This narrow correction supersedes the two registry/TLS blockers diagnosed below;
the rest of the task remains stopped and its B19/B20 acceptance gates remain open.

Changed DocView.DataAccess/Configuration/LegacyDatabaseConnections.cs:
accept both REG_SZ and REG_EXPAND_SZ through standard current-user registry reads;
the latter expands environment references. Wrong types/invalid/access failures
still refuse without fallback. TrustServerCertificate=true is inserted when absent
from each independently resolved DS_*. Explicit false/true is respected, Encrypt/
auth/server/catalog unchanged, no registry rewrite. DIV165 precedes implementation.
Public role/factory contracts unchanged; B consumers need the exact corrected source.

**Actual production parser and role factory**, no diagnostic source or TLS override:
DS_user, DS_doc and DS_person from HKCU SOFTWARE/Kesco each opened and executed
SELECT1 successfully. Eight-second per-role cancellation and5-second command budget;
metadata mode intentionally omits legacy TestConnection/GetIP. This verifies
connection/auth/TLS/SELECT1 under the current stand account, not ordinary domain
rights, SQL2008R2 or all application business queries/native settings writes.

Evidence outside Git:
- DocView-RegistryTrust-tests-74d102ed8316480db868e23abb7fc501:
  **15 PASS/0FAIL/0SKIP** (exact keys, independent roles, default/explicit trust,
  options preservation, actual isolated HKCU REG_SZ/REG_EXPAND_SZ/DWORD rejection).
  Test registry fixture is a unique SOFTWARE/DocView.Tests/GUID subtree, cleaned
  in finally; active SOFTWARE/Kesco values never edited. No unit-test SQL connection.
- DocView-RegistrySqlSmoke-Production-c257388ac0a046fd926567afcd266620:
  **3/3 SELECT_ONE_OK**, FactoryCode OK, source HKCU/ExpandString, provider assembly6.0.0.0.
  Five owned processes normal exit, whole tree zero/pipes drained/Local mutex returned.
- Prior diagnostic trust run30dbd343710b464782e7ce6f76cafef3:
  three successful roles, DS_buh short deadline. The already-started bounded
  accounting-only retry aa3979c041c34d119d35d364713f2e2f returned SQL4060/AccessDenied.
  The user explicitly confirmed DS_buh is unavailable; excluded from the final
  production smoke, no subsequent retry, substitute database or access grant.

No current-user DS_* value, connection string/password, SQL document or raw provider
message is included in Git/logs/reports. No SQL/registry/server options/DDL write,
TrustServerCertificate registry persistence, new publication or full-task restart.
The changed resolver automatically supplies this default to its existing factories;
it does not prove B's reserved Program/consumer routing has already been integrated.
Deployment runbook/inputs and typed handoff document the exact behavior.

## Follow-up: actual current-user registry connections attempted

After the stop/handoff, the user explicitly requested trying SQL connections from
the registry. This authorizes the narrow diagnostic below, not resuming the full task.
Evidence: private TEMP DocView-RegistrySqlSmoke-d9bb6b2d31c24d979faf7a697b2e5981;
product source remains8d5873c. Built a private bounded console probe referencing
the actual DocView.DataAccess resolver/executor and Microsoft.Data.SqlClient.

- All four HKCU SOFTWARE/Kesco values DS_user/DS_doc/DS_person/DS_buh exist as
  **REG_EXPAND_SZ**. Production CurrentUserSource currently accepts only REG_SZ;
  each exact production Resolve call failed **RegistryTypeInvalid** before SQL.
  This is a newly reproduced configuration-compatibility blocker, not a missing key.
- Separately, diagnostic-only source normalization used standard Registry.GetValue
  expansion, then the same actual role factory/executor in readOnlyMetadataProbe
  mode. Each attempted open plus SELECT1 had an8-second cancellation bound.
  No value/credential was printed or persisted. No environment or neighbouring
  connection fallback; original auth/TLS options preserved.
- **All four attempts failed TLS authentication**: SqlException.Number
  -2146893019 / **0x80090325**, severity20/state0. Local Windows error translation:
  «Цепочка сертификатов выпущена центром сертификации, не имеющим доверия».
  SELECT1 did not execute; no successful connection or product acceptance claimed.
- No TrustServerCertificate/encryption override, registry edit, SQL write,
  TestConnection/GetIP/settings initialization, schema checks or external send.
  Private diagnostic adapter is not applied to production. Product correction and
  the SQL certificate trust remedy remain separate required follow-ups.
- Finite supervisor exit0 means diagnostic execution completed, **not SQL success**.
  Seven owned processes exited normally, whole tree zero, pipes drained,
  no forced cleanup, unique Local mutex returned. Private console compilation
  emitted platform compatibility warnings; this is not a zero-warning product build.

Registry values and SQL connection strings are excluded from this report and Git.
The earlier statement below that SQL was not attempted applies to the previous
implementation continuation; this follow-up records the newly authorized attempts.

Implementation and testing stopped at the user's explicit request on09.10.2026.
Only this handoff/report and ordinary own-branch publication followed that request.
B19/B20 remain **InProgress**; no complete/native/domain acceptance is claimed.

Current product **8d5873c63c057cb235b7d8797853acf57e36667e**, tree
**ae874766735e4eaaa5df40b356f0bef347441835**. Ownership27/coordinator
f32e6d4ba5b4a80dd6063bd378ab55535057a0ba integrated. Mandatory requirements
DB-CONNECTIONS-LEGACY-01 (5ef9d26), LOG-SQL-NOTIFY-01 (5bdde6c),
DB-CONNECTIONS-SOURCE-02 (2b9c83b), STARTUP-SPLASH-01 (f32e6d4) acknowledged.
No moving B source merged; shared existing startup/SQL consumers remain with B.
Protected DocumentEditingHostService.cs remains untracked and unchanged, SHA256
3EBE6FE72D69E16CE8ACE151578C25E84B334C952D39A038AB8C54FDDE48A9AA.

## Completed source work

- **4019dd2**: source-compatible Version1 optional load/web/note/last-viewport
  settings, readonly original registry import, detached defaults/Cancel/Apply,
  guarded initial image/message ordering and stale-selection exclusion, independent
  window defaults, successful-frame-only metadata-matched main viewport persistence.
  New TIFF toolbar reuses guarded existing annotation/crop commands. No global
  image invalidation/cache mutation. Original-column fax/workflow stores and owned
  fax settings model/window supplied; native/demo ports explicit, no native fallback.
- **dbb95e5**: independent DS_user/DS_doc/DS_person/DS_buh factories and preflight.
  Exact current-user HKCU SOFTWARE/Kesco value has per-key priority; environment
  same-name only when absent. Empty/invalid/type/access error does not fall back.
  No common connection, derived catalog, old DOCVIEW_SQL aliases or implicit server.
  WSID/client TestConnection behavior belongs to Documents role, metadata preflight
  remains separate. Config construction performs no SQL IO and reports no secrets.
- **dbb95e5**: Logging.DisableAnonymization=true, retention1-3 days/max72h,
  date/run isolated files, safe marked-folder cleanup, readable actual classified
  diagnostics with unconditional credential/document/connection-string protection.
  Default SqlErrors.ShowNotifications=true; bounded run-owned common30s duplicate
  admission supplies one log/one optional UI notification. Actual nonmodal WPF
  notification presenter supports protected reason, close, locale and owned teardown.
- **8d5873c**: exact legacy cabinet GIF embedded as WPF Resource, source hash and
  provenance recorded. First-paint awaited before heavy initialization; immediate
  idempotent ready/error/cancel/shutdown closure; RU/EN/ET, work-area fit, no Topmost,
  taskbar entry, artificial minimum interval or helper process. Typed integration
  instructions include actual ready signal and Application.MainWindow/shutdown rules.
- Inventory, command matrix, DIV159-164, deployment DS templates/preflight/runbook,
  contracts and acceptance matrix updated. Existing earlier B19 profile/language/
  messages/links and historical package checks remain pinned below and in JSON.

Exact contracts for the next integration:
[load/operator seams](../features/b19-b20/integration-handoff.md),
[DS/log/SQL handoff](../features/b19-b20/new-mandatory-contracts-handoff.md),
[splash lifecycle/resource handoff](../features/b19-b20/startup-splash-handoff.md).

## Checks actually completed

| Evidence directory under private TEMP | Result and limit |
|---|---|
| DocView-B19-final-contract-tests-3b17d449acda4c39be5968db3d173a2f | **150 PASS, 0 FAIL, 0 SKIP**; preferences/locale/selection, DS source/factory, logging/privacy/email and SQL diagnostic admission; SQL stand excluded explicitly, no full suite |
| DocView-B19-final-probe-build-3e9f0330c673496eb7d10fbf2d745501 | DeploymentProbe build:0 warnings/errors |
| DocView-B19-splash-final-build-3a0d199e4c4046d8adf427f6c0fe9749 | Actual WPF and SqlDiagnosticProbe build:0 warnings/errors |
| DocView-B19-SqlUi-aae9e57e15774ab0be47d2931e9a7e22 | **19 actual GUI checks PASS**, DPI96: SQL connection/execution/timeout notification, close/cooldown/duplicates/Dispatcher/shutdown/log drain; actual Load defaults/Cancel/Apply/locales and Fax draft Cancel |
| DocView-B19-SplashUi-60dd130f1e8942c1bdf6050471918b42 | **29 actual GUI checks PASS**, DPI96; resource SHA from embedded assembly, visible HWND, RU/EN/ET, bounds, actual first paint before controlled slow work, synthetic main ContentRendered then close, fatal/cancel/shutdown/idempotency |
| DocView-B19-load-ui-29f01d06b88a4ce498b8b09100a3da66 | **Not passed**:43 completed checks, then child page-isolation assertion; full-path gate remains |

Successful final invocations exited normally, owned whole tree zero, pipes drained,
unique Local mutex released, no forced/foreign process cleanup. No shared admission.
UI probes above are controlled actual WPF windows with synthetic models; SQL publication
and real main startup are **not** connected/proven by these tests. Screenshot
legacy-splash-native96.png inspected outside Git; no native150/200 or paired legacy claim.
Latest150 tests bind to dbb95e5 C#; the later isolated splash was built/GUI-tested
separately. Earlier overlapping125/98/62/49/45 runs are not added to150.

Reproduction from the exact product checkout:

```powershell
$filter='(FullyQualifiedName~DocView.Tests.Preferences|FullyQualifiedName~OperatorLanguage|FullyQualifiedName~DocumentViewerContentTests|FullyQualifiedName~PreviewTests|FullyQualifiedName~ArchiveTests|FullyQualifiedName~ArchiveInteractionTests|FullyQualifiedName~DocumentWindow|FullyQualifiedName~LegacyDatabaseConfigurationTests|FullyQualifiedName~SqlDiagnosticSessionTests|FullyQualifiedName~LoggingTests|FullyQualifiedName~LoggingPolicy2026Tests|FullyQualifiedName~ErrorEmailTests)&FullyQualifiedName!~SqlStand'
& ./tools/validation/b19-b20/Invoke-ScopedCommand.ps1 -Case Tests -Filter $filter -ArtifactDirectory (Join-Path $env:TEMP ('DocView-B19-review-'+[guid]::NewGuid().ToString('N'))) -DeadlineSeconds 300
& ./tools/validation/b19-b20/Invoke-ScopedCommand.ps1 -Case Build -BuildTarget SqlDiagnosticProbe -ArtifactDirectory (Join-Path $env:TEMP ('DocView-B19-review-build-'+[guid]::NewGuid().ToString('N'))) -DeadlineSeconds 300
$probe=(Resolve-Path './tools/validation/b19-b20/SqlDiagnosticProbe/bin/Release/net10.0-windows/SqlDiagnosticProbe.exe').Path
& ./tools/validation/b19-b20/Test-SqlDiagnosticUi.ps1 -ProbeExecutable $probe -ExpectedSha256 (Get-FileHash -LiteralPath $probe).Hash -Case StartupSplash
```

Use Case SqlAndPreferences for the separate19-check controlled window path.
Commands are reproducibility instructions, not additional runs after the stop request.

## Not completed and next owner/action

1. **B integration**: DS role routing to real consumers; actual SQL boundary
   classification/publication, duplicate outer-log removal and main presenter lifetime;
   splash admission before heavy startup, actual main ready/error/cancel/shutdown,
   second-process forwarding/helper exclusions. Use the same typed contracts,
   not parallel implementations. These are open required product gates.
2. **B19 full runtime acceptance**: main load/new-child page isolation remains
   unresolved. The first assertion may involve duplicate main/child UIA IDs; retained
   main UIA element in probe, subsequent bounded runs refused unavailable foreground.
   No product fix or successful full-path verification is claimed. Actual annotation
   toolbar, full RU/EN/ET/formatting, native profile migration and complete command
   parity remain unverified. Portable and controlled-window proof is scoped.
3. **Consumer settings**: B non-Work load ordering and fax/workflow/message/barcode/
   folder-refresh/news/printer consumers require activation and actual native evidence.
   A stores/drafts/contracts are ready; no new empty command was enabled.
4. **B20 domain/native gates**:21 original BGA findings require reviewed exact B
   fixes/evidence; ordinary test-domain user/SID mapping, actual SQL2008R2 10.50
   provider/TLS/rights, approved SMB/archive/native-write fixtures and rollback owner
   are missing. SQL2022/admin/local demo evidence cannot close these gates.
5. **User-deferred work**: further publication, actual print/UDC/WIA/fax/EWS/web
   endpoints. No new package built. Old bb2640f user self-contained and4fdb22f
   private-runtime ZIP hashes/source identities unchanged; they lack the new mandatory
   DS/log/SQL/splash implementation and must not be called latest compliant RCs.
6. Native150/200/multiple monitors/high contrast/paired legacy/clean-machine/coexistence
   and separate full post-B20 UI/performance audit remain mandatory. Real test domain
   is prepared, **not deployed**. Agent stops here as requested; no new tasks begun.

First failed checks/compiler/probe errors and their dispositions are retained in
JSON. The splash's first28-check run rejected an overstrict shutdown-reason assertion:
Application.Shutdown closed its Window before Dispatcher.ShutdownStarted. Final probe
verifies actual cleanup and permits unsolicited Cancelled; explicit host Shutdown
preserves its first terminal reason. This is a corrected test expectation, not a
claimed product fix. Earlier default Application Name/active-log-directory and
classified-readable regressions were fixed before final150 PASS.

No DB/schema/procedure/grant/option mutation, native settings write, new publication,
external send or foreign cleanup was performed in this continuation. Cache/schema
checks remain OFF. Previous policy rejection below is historical, not a current blocker.

## Historical checkpoint retained verbatim below (superseded current-work labels)

The following records d6e3960 and earlier pins. Its wording about remaining independent
implementation is historical; current completion and gates are exclusively above.

# Historical A-B19-B20-DOMAIN-01 — implementation and domain package checkpoint

Status: **IN_PROGRESS_SCOPED**, not final B19/B20 acceptance. Coordinator revision24
`33871b18d9dc2e036feebcfd428a0509d7783dd9` integrated; pre-existing shared edits
preserved at `3f39d5211eb03cda5737e40520dad4e316c51feb`. Current product source
`d6e39608cfbe79c6836d4619fef9f05e4da9e367`, tree
`0fa635c30a7dd880f5d7a0c15448304b8b493e57`. See the adjacent JSON for hashes,
artifact identities, first errors and required gates. No moving B ref was merged.

## Implemented and checked

- Operator language with original SID-based SQL, separate explicit demo store,
  owned read/save/close, detached Cancel, unknown-outcome reread requirement and
  last confirmed numeric/UI culture. Static caption opt-in excludes SQL/document
  strings. RU/EN/ET main/settings UI exercised on the self-contained package.
- Typed global message preferences preserve all six original fields, write only
  changed fields of the original view, and never initialize/retry during settings
  persistence. Connected ReadTimeout/GotoNext controls; four remaining consumers
  supplied to B through DEP-A19. Applying read delay cancels obsolete waits,
  preserves accepted writes and cannot be overwritten by late startup reads.
- Bounded atomic local profiles; read-only known legacy layout import, optional
  main-window placement, corrupt/future profile protection. New independent-window
  placement defaults and typed column locale notifications preserve open-window
  independence and draft width/visibility/order; width binding captures culture.
  Initialized legacy DocGrid profiles import through explicit field/folder mappings;
  FoundQuery reads original FoundStyle and preferred new{field} keys are retained
  without registry writes. Captions/raw sort/authorization data are excluded.
  Main headers retain the confirmed locale after sort/context changes. ShowPagesPanel
  uses the existing bounded display owner; open views remain independent, without
  decoder/selection/page/cache mutation. The no-image suppression gate remains.
- Local link display preferences use the same Version1 profile/queue, readonly
  import of three known Document registry keys, detached Cancel/defaults/Apply and
  typed sort/threshold defaults for future popups. Existing popups and explicit
  caller preferences retain their captured settings. Original two-argument profile
  constructor/deconstruction remain available. SQL reader/rights/queries unchanged;
  imported LinkMode is retained with a disabled control, as documented in DIV-158.
- Clean pinned Release publication in both private-shared-runtime and independent
  self-contained modes, AMD64/native assets/locales, manifest/ZIP hashes, bundled
  notices and dependency metadata. Provenance/redistribution review is scoped,
  not a complete supply-chain or production-license acceptance.
- Packaged read-only metadata/archive preflight, config example and first-domain
  runbook. Product startup/TestConnection/GetIP/settings behavior is a separate
  integration phase; it is never called automatic read-only preflight.

Latest45 targeted tests passed, zero failures/skips; WPF Release build passed with
zero warnings/errors. Earlier49 thumbnail,62 profile/caption and98 passive-message
checks retain their exact evidence; overlapping counts are not added. New link
regressions prove original import/default/clamp, detached draft and count validation,
old JSON/roundtrip, unknown/future byte protection, public compatibility, captured
old/new popup settings and explicit override. Tests/build bind to C# committed in
d6e3960. Its actual developer GUI passed45 assertions (including trust/availability
checks): defaults/invalid count, Cancel/Apply/reopen, defaults Cancel, owned Escape,
RU/EN/ET title and input names, normal main exit. Four own processes exited normally,
whole-tree zero and pipes drained; unique mutex returned. Earlier thumbnail
regressions prove old JSON/default/false/corrupt protection, independent views and
no extra read/render or cancellation of an in-flight decode. Tests/build ran on
the C# content subsequently committed in f50ae2d. Source a338468 actual developer
GUI passed settings/Escape/RU→EN→ET→RU, sorted headers, columns and independent
placement/reopen. Previous f50ae2d developer GUI passed thumbnail hide, unchanged
page/main view, new-child restore, show, placement and normal child/main shutdown.
Native DPI96, explicit demo data/rendering and installed .NET; this is not newly
published/runtime-isolated/ordinary-operator acceptance.

User clarified on09.10.2026 that publication was one-time; further publication
builds are deferred. An already-running publication was cancelled: all49 owned
processes exited, pipes drained, job whole-tree zero and unique mutex returned.
Exit-1 is cancellation, not successful publication. Its unaccepted partial folder
remains because automatic tool review rejected deletion (`blocked by policy`,
no detailed reason supplied). No deletion workaround was run. The original user
ZIP and protected user-file hashes remain unchanged.

Integrity regression:26 assertions, including fresh PS5 assembly
loading and nested ZIP paths. Actual self-contained ZIP restore:25 assertions,
including missing config/helper, malformed/unsafe/secret config, unavailable local
SQL and missing local SMB share, readonly archive access and preserved own settings,
documents, original package and restored-copy integrity. SQL metadata was **local
SQL2022 major16**, not SQL2008R2 or real-domain acceptance.

Actual published helpers rendered four native TIFF/PDF frames (pages0/2,750×1000)
and exited on owner EOF. Browser/IE hosts rejected ownerless EOF and terminated;
**CEF/IE navigation was not tested**. Corpus is small project-owned synthetic data;
generated larger fixture was not decoded, no benchmark/full-suite/stress sweep.
Parent/worker CPU, memory and handles are retained in private receipts. Concurrent
checks mean their timings must not be treated as comparative benchmarks.

## User's self-contained package

Source **bb2640f37c0866705d5c43994c017967fffc3de3**, tree
768d2c61c57c0a9fa950c668ce5b524f31f28fd4. This sealed package predates the latest
independent-window/typed-column follow-up; it is not silently replaced.

`C:\docView_migration\publish\DocView-win-x64-B19B20 SelfContained А 63f226b8795449f48b40a21f03d4a8fc.zip`

ZIP456182633 bytes (~435MiB); unpacked receipt969972850 bytes (~925MiB), plus small
receipt/manifest files. ZIP SHA256:
`83E7B9249343ECCC38D487B77F6F10298B5FDB64A0FAC40BD2A67BFA725D25AA`.
Manifest SHA256:
`AEDC3780795E75E4577F87AA429104E54D183AED38296B3CDF7191C7683FAB87`.
Runtime10.0.12, SDK10.0.401 at build time; no installed SDK/.NET10 needed to run.
Actual main demo UI passed Cancel/defaults/invalid delay/zero roundtrip, owned
foreground-checked Escape, RU→EN→ET→RU and normal exit. Actual HWND DPI96 only.
This is not a clean-machine/ordinary-user/paired-legacy run.

Self-contained singlefilehost links CoreCLR statically, so absence of a separate
coreclr.dll module is expected. The probe checks the pinned executable's runtime
descriptors, known Microsoft superhost and rejection of ordinary apphost; helpers
are checked by their loaded private coreclr.dll origin. Reference:
[Microsoft runtime10.0.12 build](https://github.com/dotnet/runtime/blob/v10.0.12/src/native/corehost/apphost/static/CMakeLists.txt),
[Windows exports](https://github.com/dotnet/runtime/blob/v10.0.12/src/native/corehost/apphost/static/singlefilehost.def).

## Reproduction and SQL server configuration

Read [runbook](../deployment/test-domain-runbook.md) and
[required inputs](../deployment/test-domain-inputs.md). Restore **the entire ZIP**
to a new folder; never overwrite an old package or place logs in the sealed package.

```powershell
& '<reviewed-tools>\Restore-DocViewPackage.ps1' `
  -Zip '<candidate.zip>' `
  -ExpectedSha256 '83E7B9249343ECCC38D487B77F6F10298B5FDB64A0FAC40BD2A67BFA725D25AA' `
  -Destination '<new test folder>'
$env:DOCVIEW_SQL_SERVER = 'test-sql.domain.example\INSTANCE'
$env:DOCVIEW_SQL_AUTH = 'Windows'
& '<new test folder>\DocView.Presentation.Wpf.exe'
```

Server is read from **DOCVIEW_SQL_SERVER** in process environment first, then the
current-user environment; absent means localhost. Document catalog is fixed as
`Документы`; native Windows identity needs original Inventory/Reference rights
and SID mapping. Remote SQL uses mandatory TLS and certificate validation. No
credentials, certificate bypass, master reinstall, schema/DDL/grants or simulator
fallback are supplied. Optional accounting server/catalog and approved web origins
have separate existing environment variables documented in the runbook.

Reproducible source commands:

```powershell
git diff --stat 33871b1 d6e3960
& tools/validation/b19-b20/Invoke-ScopedCommand.ps1 -Case Publish `
  -PackageMode SelfContained -Destination '<new outside-Git folder>' `
  -ArtifactDirectory "$env:TEMP\<new invocation>" -DeadlineSeconds 900
& tools/validation/b19-b20/Test-PublishedHelpers.ps1 `
  -PackageDirectory '<candidate>' -ExpectedManifestSha256 '<trusted manifest hash>'
& tools/validation/b19-b20/Test-PublishedPreferences.ps1 `
  -PackageDirectory '<current candidate>' -ExpectedManifestSha256 '<trusted hash>' -ExtendedPreferences
```

## Current-source checks and open work

The separate4fdb22f private-runtime candidate published successfully;
native helpers and package-only preflight passed. Its first extended GUI attempt
passed runtime origin and initial message settings checks, then Windows refused
owned foreground after Cancel. A follow-up with bounded activation also failed
GUI_FOREGROUND_UNAVAILABLE. No foreign input was sent; own processes exited,
job whole-tree cleanup was proved and invocation mutex returned. Current-source
column/independent-window tests now pass on separate developer-build pins, not on
that sealed package. Self-contained bb2640f is not relabelled as the current source.
The f75e5d0 follow-up has source/test/build and normal-window-path GUI evidence;
neither sealed package is relabelled as containing it. The first new regression
compile used the wrong synthetic DTO property MessageId; corrected to Id before
the98-test success. This first error is retained rather than replacing history.

Own remaining work is still visible in [inventory](../features/b19-b20/settings-inventory.md)
and [command matrix](../features/b19-b20/command-ui-matrix.md): remaining web/annotation
pane/startup/last-position consumers, wider language/formatting and command runtime
coverage; the unused source LinkMode remains deliberately read-only. These are not
all external blockers or all reassigned to B. Current shared command predicates are
preliminary; B owns context projection and functional B01–B18 remediation.

First errors of this continuation are retained in JSON: missing Application namespace
before62-test pass; UIA selection left an open popup; SelectionPattern.GetSelection
was the wrong probe API (Current.GetSelection is correct), so successful reopen
was initially reported as a failed last action. Temporary lifecycle instrumentation
proved creation/Closed and was removed. Thumbnail whole-settings GUI initially
failed foreground admission; focused own-PID UIA avoids menus/keyboard. WindowPattern
close stalled once; normal WM_CLOSE to verified own HWND completed the actual WPF
Closing/drain path. Final GUI passed20 assertions, native96, normal exit and no
forced process cleanup. Earlier failures are not erased or reported as product bugs.

Link follow-up first errors are retained: five test invocations initially used Int32
InlineData for nullable Double, corrected before44 and final45 passing checks; a
new probe branch was inserted in a skipped scope, caught and moved before launching
GUI. The first link GUI passed core settings/Escape and switched to English, then
foreground admission failed before opening the translated dialog. The second
bounded run completed all45 assertions with normal owned foreground. Probe now has
a scoped exact-PID UIA preference-menu fallback without keyboard/mouse input; this
successful run did not exercise that fallback and does not prove its runtime behavior.

B20 cannot close over the21 pinned BGA findings (4P1/15P2/2P3), untested ordinary
rights/SQL2008R2/native integration or USER_DEFERRED endpoints. Required inputs:
dedicated test domain/ordinary operator and SID mapping; SQL DNS/instance with
trusted TLS and actual10.50 endpoint; permitted archive/SMB fixtures and mutable
save/settings targets with rollback owner; approved web origins/cookies/ports.
Devices/print/fax/EWS remain USER_DEFERRED. Native DPI150/200/high contrast/paired
legacy/clean-machine/coexistence and separate post-B20 full UI/performance audit
remain mandatory gates. Real test domain has been **prepared, not deployed**.

No shared stand admission, foreign cleanup, protected user-file change, schema
check, default cache enablement or extra server-owned write was introduced.
