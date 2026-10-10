# Visual findings and disposition

Task B-LEGACY-UI-POLISH-09, revision35. Product0dd9fa3; tool-only extension3726565. Read together with inventory.csv, runtime-scenes.csv, image-manifest.csv, earlier-image-manifest.csv and the exact A handoff.

| ID | Before / issue | Change / result | Evidence / status |
| --- | --- | --- | --- |
| B09-V01 | Dialog action factories differed: thin settings/callback/news actions, inconsistent padding/font/background across new save/output/annotation dialogs | Explicit ActionButton retains the OS Button template, sets source-derived minimum87×27, padding8/3, centered content, rounding/snapping. Dialog helper keeps Microsoft Sans Serif11/systemControl. FeatureVisuals delegates to original FeatureUi handler factory | Priority/features/editor/save/extras before and RU/EN/ET after; FIXED_SCOPED_NATIVE96 |
| B09-V02 | Early Save footer actions stretched to status-row height (about47px) | Bottom alignment on Save/rendition footer actions; no status content removed and no handler/default changed | Save normal/expanded before and after; actual Save accept height regression checked; FIXED_NATIVE96 |
| B09-V03 | Long Defaults captions clipped in fixed-width settings actions | Source minimum with content growth instead of fixed width; RU/EN/ET normal/min viewed | Load/Link/Workflow/Message/OperatorLanguage; FIXED_NATIVE96 |
| B09-V04 | Newly composed text actions lacked consistent explicit language marking | Existing translator used via explicit button marking;48 added EN/ET dictionary entries, existing entries preserved | EN/ET actual HWND captures; FIXED_ACTION_CAPTION_SCOPE, not full localization |
| B09-V05 | A-owned electronic-form print chooser still uses Segoe12/default sizing | Exact three-button/Dialog style patch prepared; physical A file not changed | Actual chooser normal/min, H01; HANDOFF_SOURCE_PROPOSAL_ONLY |
| B09-G01 | BGA020/S04 suspected maximize/restore bounds drift | No defect reproduced in three actual HWND cycles; MainWindow.Layout unchanged | shell-geometry.json stable max/restored bounds; VERIFIED_NOT_REPRODUCED_NATIVE96 |
| B09-G02 | Combo popup Escape closes its parent | Nine RU cases retained; visual edits preserve original key handlers | H02; FUNCTIONAL_HANDOFF_A, not keyboard PASS |
| B09-G03 | Web Close reenters Closing with synchronous cleanup | Real failure before and after style changes; proposed queued close patch | H03; FUNCTIONAL_HANDOFF_A, not web runtime PASS |
| B09-G04 | Stand root auto-initializes fixed shared fixtures and composes fax | Root not launched; individual production windows exercised independently | H04; BLOCKED_SCOPE_LIFECYCLE_SEAM |
| B09-G05 | Other native DPI unavailable | Exact expected120/144/192 vs actual96 receipts | BLOCKED_ENV; raster samples are supplemental only |
| B09-G06 | EN/ET native foreground unavailable; some peers lack names/labels | Traversal/peer evidence retained separately from native input | keyboard-accessibility.csv; BLOCKED_ENV/native input, UIA_METADATA_GAPS |
| B09-G07 | Static body/status and some untranslated literal actions remain RU | Preserve existing content; no translation of VM/document/SQL content; full language coverage not claimed | H05 and EN/ET images; EXISTING_LOCALIZATION_GAP |

Unchanged exact evidence: classic catalogs/search/folders/person/metadata/work/messages/rights/links panes were opened with synthetic ports, retaining their existing source-derived compact controls. Main/editor/toolbars use their existing artwork, split and source dimensions; no icon asset change was justified. A text action is not imposed on compact icon/ellipsis controls or classic75×23 catalog buttons. DocumentWindow/DocumentContentSurface/ThumbnailStrip were additionally hosted through the real viewer; its1×1 synthetic renderer frame is fixture data, not evidence of real PDF/TIFF rendering quality. Detached-copy fixture likewise uses controlled pages and invokes no archive write.

States actually captured are listed per scenario: empty/loaded/selected, read-unavailable, disabled permissions, warning, partial/completion, Unknown/recovery, early/expanded Save, annotation kinds and minimum geometry. No blanket claim for transient loading, every child focus-return route, all OS themes, every possible backend error or all production permissions. Default-No/default-Cancel and unavailable actions remain visible; no unsupported feature was enabled by style.

The representative OperatorLanguage native hover and pressed states were captured using bounded input to its owned Cancel button. The system WPF Button template supplies the remaining standard states; disabled/default/focus states were viewed in actual dialogs. This does not claim pointer-state tests for every button type or high-contrast/screen-reader acceptance.
