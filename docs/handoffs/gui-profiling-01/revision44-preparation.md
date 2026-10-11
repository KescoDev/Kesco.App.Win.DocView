# Agent B — R44-2 prepared independent tooling

Status: **TOOLS_PREPARED_WAITING_R44_IMMUTABLE_PAIR**. Overall acceptance remains false. Product source was not edited. This preparation does not repin revision43 GUI results to the new menus.

## Implementation

Runner source `dedb92bb` replaces direct editor output lookup with the actual owned Page/Thumbnail context menu, Download/Print group expansion and Selected/All leaf invocation. Popup lookup includes separate top-level UIA trees but requires exact process/start/session/native-window identity. Duplicate exposures of the same RuntimeId are deduplicated; distinct visible instances remain an error. Opening captures the product menu snapshot through its normal Opened event; no product reflection or direct ViewModel invocation is used.

The new declared `OutputMenus` module contains eight chooser cases (two surfaces × two groups × two scopes), four negative selection/revision cases and two temporary PDF exports with selected/all page-count checks. Normal range selection commits with Enter. Revision invalidation uses the actual editor FlipHorizontal action followed by Undo; disabled output leaves are inspected without invoking them. Own popup/chooser cleanup retains the original failure together with any cleanup failure. Physical input waits for exact owned foreground and focus; failure becomes `SETUP_BLOCKED`, never PASS, and stops the invocation.

Physical cancellation receipts now retain state failures before compensation. After a successful Escape assertion, the route performs another ordinary physical drag and restores its own original state, proving that the gesture lifecycle remains usable. Preview and editor remain separately declared targeted pilots.

## Fresh preparation checks

Automation ZIP SHA256: `B2181ECA9A6ED213908C2A20221A452DAF346E4B2BEFAAB334A47B7C6AC8A9D5`.

Local artifact: `C:\docView_migration\artifacts\AgentB-GuiProfile\Revision44\DocView-GuiProfile-Automation-3f35f6168b0f4149b794c2dda2f719b4.zip`. This self-contained bundle includes neither DocView nor documents/credentials. Domain execution does not require an SDK.

Four fresh bundled checks passed with PATH restricted to System32 and an absent DOTNET_ROOT:

- Acceptance manifest, including required SETUP_BLOCKED not being successful acceptance.
- Controlled own WPF menus: real UIA popup/group/invoke for eight routes, empty visual selection and stale-revision disabled guards, plus injected opening and cleanup failures retained together.
- Separate resize primary/state/cleanup failure receipt.
- Thumbnail state/anchor oracle.

The controlled menu fixture opens its own context menu on its WPF dispatcher; it does **not** validate physical opening or actual product behavior. Hooks are restricted to the current process. A fixture single-selection configuration error was corrected to Extended before this successful bundle; the earlier failed smoke remains failed.

Normal parent build was checked independently under exact product checkout `8ddc8aa09a3b87a355f65acb995b1d7df30431ee`, using a new B-only runner directory, normal Directory.Build.props and Managed condition. Build and acceptance smoke passed. This is a parent/build compatibility check, not new-product GUI acceptance.

Machine-local typed receipts: `Revision44/prepared-smokes.json`, `pinned-normal-props-build.json`, `validated-bundle-receipt.json`, `prepared-route-hashes.json`. Private pilot routes reuse existing authorized PDF125 (three pages); no new archive data was created. Protected DocumentEditingHostService.cs remains blob `abf9a00dd0f61be53ee2f8530d805368d6b83e76`; untracked experiments are preserved.

## Remaining gate and next execution

At the last remote check, A tip was `fde5cc97b1bb788b058f986975da99c924f82914`: coordinator queued later console work; no new R44 Escape product commit or immutable backend pair was published. Old 9b7 packages lack the latest menu UI and retain the confirmed Escape failure. Running this new route against them would not establish R44 acceptance.

Once A publishes the clean same-source Managed/Native pair with latest visual commit and Escape fix: verify source/tree/manifests/runtime identity; run the short OutputMenus pilot and physical preview/editor pilots first. Only passing pilots admit the agreed three-observation Core/Full matrix per backend. A confirmed failure gets a short reproducer rather than repeated long failed series.

Revision43 Core 3/3 per backend and 324+66 worker checks remain scoped to their original pins. Unchanged codec evidence can be inherited only after explicit source/binary/protocol comparison. Full/heavy, independently displayed PDF, Wang and atomic-output gaps remain open. No merge or production acceptance is requested by this preparation.
