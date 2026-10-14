# Agent B60 delivery for review

Date: 2026-10-14. Branch: `codex/agent-b-60-2026-10-14`.

**B60-01 OPEN — partial implementation, exact host handoffs and missing capabilities documented.**
**B60-02 USER_REPORTED_PASS — user confirms disappearance is resolved by LegacyHost x86 in the reported scenario.**

## Delivered source

Menu source and validation helper pin: `e564d79665e638cc9fc570f654ae20bdbd3d9c7c`. Shared historical base: `a7edd2061658dfda06d8e97cc48be99c59a68a1a`. No current A60 product branch was imported.

- Shared archive/disk/scanner/outer-scanner menu descriptors, normalized separators and command resolver.
- Main archive menu integration, existing operation commands, captured identity guards, copy code/name, single/multiple separate-window opening; exact document-list keyboard adapter.
- File menu module prepared for A-owned host, editor save commands retain page/revision/fragment guards.
- Linked-list module orders existing commands, copies captured ID/name; patch fixes the existing late-selection Open target and protects mutation handlers against stale menu selection.
- Source inventory, explicit unimplemented contracts and three exact A patches. No placeholders represented as completed operations.

See [legacy menu matrix](legacy-menu-matrix.md) and [handoff](../../handoffs/agent-b-60/README.md). Actual source menu order and distinct selection families are covered; typed child/answer forms, configured HTTP link/custom clipboard compatibility, non-Work membership/multi-placement, external Open/Properties, some secondary dialogs/header integration still require the listed capabilities. Therefore this is not full menu acceptance.

## Validation

1. `dotnet build tools/validation/menus-60/MenuProbe60.csproj -c Release -p:GenerateDocumentationFile=false -v quiet`: PASS. One existing fixture unused-field warning in incremental build.
2. `dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release -p:GenerateDocumentationFile=false --filter FullyQualifiedName~LegacyListMenu60Tests -v quiet`: PASS, 5 tests.
3. Actual WPF synthetic-main probe, sequential finite processes, Legacy/Light/Dark: PASS, **21 checks per theme**. Results and popup screenshots in evidence/. Includes 0/1/multi, clipboard, keyboard adapter, captured guard, no fixture-card replacement, separators, linked module order/clipboard/stale guard. No production SQL or destructive production actions.
4. All three handoff patches pass apply check. Separate detached worktree `C:/docView_migration/validation-b60-menus-e564d796` at the exact source pin plus only `file-list-menu.patch`, `document-list-shortcuts.patch`, `linked-document-menu.patch`: build PASS, 25 existing warnings, 0 errors. This validates patch composition against the stated base, not integration with A's later row work.
5. The same finite synthetic GUI probe is run against that patched worktree, in all three themes; results recorded separately as combined-theme evidence. It does not instantiate every secondary host or certify physical right-click routing.

Commands run with a 60-second process deadline and cleanup limited to their own PID. No Full/soak. A must perform the exact current-A+B row selection/right-click/keyboard integration before full acceptance. Main-card identity is a fixture observation, not a production SQL count measurement. Person submenu's existing bounded reads remain separate from image admission.

## Incident and publication

[Root-cause evidence and publication pin](signalr-resolution.md): deployed Silver4JS declares a native pointer output as uint; production x64 dump matches a truncated pointer in Silverlight string conversion. x86 compatibility delivery preserves the control and was confirmed working by the user. No transport regression or broad cross-browser acceptance is inferred from this user result.

Existing delivery `C:/docView_migration/publish/DocView-Native-LegacyHost-x86-20261014.zip` remains unchanged. Its source/helper pin is a7edd206, **not** the later menu pin. Source SHA, manifest and component checks are in the incident report. Menu changes require integration/review before a new delivery.

## Preserved boundaries

No A-owned product file was committed by B. No protected host source was inspected or edited. No fax, SQL timeout, page admission/cancellation, thumbnail rotation/cache, integration/main, or deployment-profile rewrite. Existing local artifacts/experiments retained. Submit ordinary push only to B60 and await coordinator review; ownership assignments remain unchanged.
