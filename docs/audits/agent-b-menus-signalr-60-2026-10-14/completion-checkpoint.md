# B60 completion checkpoint — 14 October 2026

Product/helper pin: `bbcfd56faef1eeb85bc31bfb916e52e0c18025f8`, pushed to `codex/agent-b-60-2026-10-14`. Includes UTF-8/1251 policy commit `b7455044` and archive metadata recovery `4c0d5bb9`.

Exact combined validation: A `80210635d7ff1605b459ccc08fdf93367cbde4f0` + B product overrides + exact integration artifacts listed in `final-combined-source.json`. The manifest records SHA-256 of every override, including A-owned patched files. No foreign product files were committed to B; no integration/main changes. Protected host was not read, changed or hashed.

## Completed changes and checks

- Captured menu consumers: typed child/answer forms with fresh authorization; metadata-gated AddForm; HTTP plain text/CF_HTML; file Open/Properties; existing-window links; candidate Show/Rights; batch placement; EndWork consumer plus exact captured-ID host patch. Selection revisions also cover return-to-same-row, person submenu paging and found-list removal.
- Person submenu is offered only when the admitted catalog grouping contains persons. No preferences query is added to menu construction.
- Metadata fallback opens despite size/page-count mismatch, keeps DB metadata unchanged, writes the legacy-format pending-mail stub with twenty-minute suppression. Native 11562 Wang marker/text handling and strict UTF-8 then 1251 policy are retained.
- Updated metadata display handoff for A80210635 preserves A60 individual page rotations. The older patch did not apply to the changed thumbnail signature; it must not be forced or used to replace A's whole file.
- Native WPF combined build: PASS. Existing ManagementFilters CS9124 warning retained.
- Native combined focused tests: **21 passed, 0 failed**. Includes archive actual-page navigation/thumbnail tests, mismatch mail suppression, encoding defaults, typed admission/preflight, clipboard and menu policy. TRX: `artifacts/menu-consumer-handoff/final-tests/b60-final.trx`.
- Combined actual WPF synthetic probe: **30 passed per theme** Legacy/Light/Dark. Evidence: `artifacts/menu-consumer-handoff/combined-final-{Legacy,Light,Dark}/menu60.json`. Own processes exited. This checks actual WPF menus/clipboard and guarded adapters; it is not native mouse/keyboard end-to-end or live SQL acceptance.
- A first helper build overlapped native-shim configuration and failed CMake compiler detection. After the native test build finished, the sequential helper build passed; failed and successful logs are both retained. Product source was not changed to conceal that failure.

Commands used: `dotnet build .../DocView.Presentation.Wpf.csproj -c Release -p:DocViewTiffBackend=Native -p:DocViewSkipPublishedWorkers=true -p:GenerateDocumentationFile=false -m:1`; `dotnet test .../DocView.Tests.csproj -c Release -p:DocViewTiffBackend=Native` with the seven focused test-class filters recorded in the TRX; `MenuProbe60.exe <new-evidence-directory> <Legacy|Light|Dark>` with a 15-second per-process supervisor.

## Integration and genuine remaining work

Apply [the exact handoff](../../handoffs/agent-b-60/menu-consumer-completion.md), including composition, shutdown and EndWork patches. Use `page-count-display-A80210635.patch` for this A base. A's applied commit and final actual-input/row-selection acceptance are pending.

B60 full legacy parity remains OPEN: Loop/outer-scanner/picker host contracts, archive-delete/read-mark admitted facts, and the universal document-picker callback behind legacy ConfirmTypeDialog's existing-document button are unavailable in the checked host contract. The typed confirmation currently offers Yes/No. Legacy CLR-object `DocViewCopy` cross-client serialization is not implemented; ordinary text and HTML are implemented and tested. These are explicit limitations, not PASS by descriptor or by compilation.

Production typed-form SQL/server navigation remains OPEN; no live SQL writes or schema checks were run. SignalR transport was not reinvestigated; the user's successful x86 LegacyHost scenario remains recorded. SMTP remains a pending-connector stub by user instruction.

No new distribution was published: the final integrated source has not passed the required coordinator review. The previous x86 ZIP is unchanged. Per the active completion task, this checkpoint is submitted for review; no autonomous product merge is performed.
