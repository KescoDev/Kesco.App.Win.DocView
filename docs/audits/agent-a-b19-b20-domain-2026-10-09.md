# A-B19-B20-DOMAIN-01 — implementation and domain package checkpoint

Status: **IN_PROGRESS_SCOPED**, not final B19/B20 acceptance. Coordinator revision24
`33871b18d9dc2e036feebcfd428a0509d7783dd9` integrated; pre-existing shared edits
preserved at `3f39d5211eb03cda5737e40520dad4e316c51feb`. Current product source
`f75e5d06454bbe43c6276898de1e6bcc9696643b`, tree
`d7a839403f77a4f0fa9e30b06e3c091e498027fd`. See the adjacent JSON for hashes,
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
- Clean pinned Release publication in both private-shared-runtime and independent
  self-contained modes, AMD64/native assets/locales, manifest/ZIP hashes, bundled
  notices and dependency metadata. Provenance/redistribution review is scoped,
  not a complete supply-chain or production-license acceptance.
- Packaged read-only metadata/archive preflight, config example and first-domain
  runbook. Product startup/TestConnection/GetIP/settings behavior is a separate
  integration phase; it is never called automatic read-only preflight.

98 targeted tests passed, zero failures/skips; WPF Release build passed. The latest
follow-up removes a UI wait behind an obsolete passive read. Its cancellation-ignoring
reader regression proves immediate panel geometry, latest rows and unchanged viewport.
Tests/build ran on the C# content subsequently committed in f75e5d0. Earlier66
tests cover4fdb22f; sealed packages are retained at their original pins. Current
f75e5d0 follow-up has **no actual GUI acceptance yet**. Integrity regression:26 assertions, including fresh PS5 assembly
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
git diff --stat 33871b1 f75e5d0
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
column/independent-window GUI acceptance remains open, not a proven product bug
or an accepted gate. Self-contained bb2640f GUI success does not close this gate.
The later f75e5d0 passive-read follow-up is separately source/test/build verified;
neither sealed package is relabelled as containing it. The first new regression
compile used the wrong synthetic DTO property MessageId; corrected to Id before
the98-test success. This first error is retained rather than replacing history.

Own remaining work is still visible in [inventory](../features/b19-b20/settings-inventory.md)
and [command matrix](../features/b19-b20/command-ui-matrix.md): exact legacy column
style/key migration disposition, pane/startup/last-position and link-view preference
consumers, wider language/formatting and command runtime coverage. These are not
all external blockers or all reassigned to B. Current shared command predicates are
preliminary; B owns context projection and functional B01–B18 remediation.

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
