# A57 focused validation

Run `Invoke-Checks.ps1 -Mode Tests|Gui -ArtifactDirectory <new private TEMP path> -DeadlineSeconds 300` from the repository. Default backend remains Managed. Every invocation has its own Local mutex and finite owned process-tree supervisor; results include harness-result.json and invocation-release.json. The GUI mode builds the probe and actual WPF sources; it does not create a distributable.

Tests cover eager metadata pagination/traversal, partial/cancel/refused cursors, stable scanner identities, watcher coalescing/overflow, unified profile migration/storage and panel SQL entry/release ownership, plus directly affected existing regressions.

GUI uses synthetic archive metadata and page rendering in actual WPF, an actual private local TIFF/owned imaging worker for dirty close guards, and own TEMP metadata fixtures. It checks 0/1/2 selection, viewer rotation, legacy icons/variant glyphs, narrow layout, eager scanner enumeration/deep changes, minimize/restore and explicit Cancel/Discard, independent panel leases. Local UNC uses the built product apphost and existing localhost administrative share, with a30-second outer deadline and explicit Blocked status if unavailable. No shares/ACL/registry/database mutations or production domain claims. DPI is observed, never changed globally.

Screenshots are RenderTargetBitmap captures of the actual WPF visual tree. Routed commands and selection changes are automated; this is not physical mouse/UIA evidence or pixel-perfect legacy acceptance. Inspect gui57.json for individual checks and scope.
