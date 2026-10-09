# A-B19-B20-DOMAIN-01 — implementation and domain package checkpoint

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
