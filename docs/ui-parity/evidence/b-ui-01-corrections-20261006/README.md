# B-UI-01 — curated synthetic visual evidence

73 real, individually viewed PNGs:38 historical shell artifacts,20 dialog pair images,
one newly reviewed historical Found before image, five pre-correction rule state
images, five final rule state images and four normal demo minimum images.

This is the explicit privacy-reviewed subset authorized by coordinator8bd0c3c.
Original bytes and SHA256 are retained; only synthetic names/messages/documents
are visible. PNGs have no text/EXIF chunks. No raw logs/TRX/profiles/production
screenshots are included. [Manifest](manifest.json) contains attribution and hashes;
[source fingerprints](source-fingerprints.json) bind product/helper code to7b2ad12.

Legacy is SOURCE_REFERENCE_ONLY. Before means an actual earlier WPF build, never
a reconstructed legacy screenshot. Older missing client/binary facts are marked
NOT_CAPTURED; a PNG frame is not inferred native client geometry. State probes
use real product views/controllers in a synthetic dependency host, separately
labelled from normal demo. Current rule client624×511 is measured at native96.

The bundle was first committed locally at9d00a6470a7f5e92ef61c0bdb134639611c61c76.
The subsequent explicit user instruction authorizes ordinary publication with
`codex/agent-b-legacy-ui`. Coordinator visual review remains pending; this index
claims no independent acceptance.

[Legacy inventory](receipts/legacy-runtime-inventory.json) is read-only metadata:
the EXE and Framework are present, but binary/source equivalence is unverified
and current-user startup DB options are absent. It contains no connection values
and does not establish legacy launch success.

Useful comparisons:

| Region | Before | After / corrected |
| --- | --- | --- |
| Work normal | [baseline](shell/baseline-full-after-wait/work-normal.png) | [borderless current](shell/layouts-focused-current/work-normal.png) |
| Work minimum | [720×350](shell/baseline-full-after-wait/work-minimum.png) | [720×430](shell/layouts-focused-current/work-minimum.png) |
| Work maximized | [empty baseline](shell/native-splitter-baseline-after-wait/work-maximized-empty-selection.png) | [empty current](shell/layouts-focused-current/work-maximized-empty-selection.png) |
| Catalog | [baseline](shell/before/Catalog/artifacts/catalog-person-type.png) | [current shell snapshot](shell/after/Catalog/artifacts/catalog-person-type.png) |
| Found | [baseline](shell-found-baseline/before/SourceSearch/artifacts/03-saved-query-main-grid.png) | [current shell snapshot](shell/after/SourceSearch/artifacts/03-saved-query-main-grid.png) |
| Actual Document popup | [baseline](shell/messages-layout-baseline/document-menu-popup.png) | [current](shell/messages-layout-current/document-menu-popup.png) |
| Message placement0 | [baseline](shell/messages-layout-baseline/messages-0.png) | [current](shell/messages-layout-current/messages-0.png) |
| Message placement1 | [baseline](shell/messages-layout-baseline/messages-1.png) | [current](shell/messages-layout-current/messages-1.png) |
| Message placement2 | [baseline](shell/messages-layout-baseline/messages-2.png) | [current](shell/messages-layout-current/messages-2.png) |
| Messages hidden | [baseline](shell/messages-layout-baseline/messages-hidden.png) | [current](shell/messages-layout-current/messages-hidden.png) |
| Rule busy | [before correction](rule-states/baseline-states-final/busy.png) | [corrected](rule-states/final-states/busy.png) |
| Rule chooser | [before correction](rule-states/baseline-states-final/chooser.png) | [corrected](rule-states/final-states/chooser.png) |
| Rule minimum | [previous edited default](dialogs/focus-preserved/FolderRules/artifacts/rule-editor.png) | [corrected minimum](rule-states/rule-editor-postcommit-warm/rule-editor-minimum-long-name.png); sizes intentionally differ |


All image paths below are relative to this index. Exact state/source details
including historical dirty-tree attribution are in manifest.json.

| Image | Source / attribution |
| --- | --- |
| [dialogs/before/Catalog/artifacts/source-grouping-dialog.png](dialogs/before/Catalog/artifacts/source-grouping-dialog.png) | b2932ba0212052392787758ba763191a73214175 |
| [dialogs/final/Catalog/artifacts/source-grouping-dialog.png](dialogs/final/Catalog/artifacts/source-grouping-dialog.png) | 976f1dec2f5eace40e61d2755d120c4560778dd7 |
| [dialogs/before/Catalog/artifacts/source-organization-cancel.png](dialogs/before/Catalog/artifacts/source-organization-cancel.png) | b2932ba0212052392787758ba763191a73214175 |
| [dialogs/final/Catalog/artifacts/source-organization-cancel.png](dialogs/final/Catalog/artifacts/source-organization-cancel.png) | 976f1dec2f5eace40e61d2755d120c4560778dd7 |
| [dialogs/before/SourceEditors/artifacts/10-printed-form-chooser.png](dialogs/before/SourceEditors/artifacts/10-printed-form-chooser.png) | b2932ba0212052392787758ba763191a73214175 |
| [dialogs/final/SourceEditors/artifacts/10-printed-form-chooser.png](dialogs/final/SourceEditors/artifacts/10-printed-form-chooser.png) | 976f1dec2f5eace40e61d2755d120c4560778dd7 |
| [dialogs/before/FolderCreate/artifacts/validation.png](dialogs/before/FolderCreate/artifacts/validation.png) | b2932ba0212052392787758ba763191a73214175 |
| [dialogs/final/FolderCreate/artifacts/validation.png](dialogs/final/FolderCreate/artifacts/validation.png) | 976f1dec2f5eace40e61d2755d120c4560778dd7 |
| [dialogs/before/FolderDelete/artifacts/confirmation.png](dialogs/before/FolderDelete/artifacts/confirmation.png) | b2932ba0212052392787758ba763191a73214175 |
| [dialogs/final/FolderDelete/artifacts/confirmation.png](dialogs/final/FolderDelete/artifacts/confirmation.png) | 976f1dec2f5eace40e61d2755d120c4560778dd7 |
| [dialogs/before/FolderRules/artifacts/rule-list-after-apply.png](dialogs/before/FolderRules/artifacts/rule-list-after-apply.png) | b2932ba0212052392787758ba763191a73214175 |
| [dialogs/corrective-serial/FolderRules/artifacts/rule-list-after-apply.png](dialogs/corrective-serial/FolderRules/artifacts/rule-list-after-apply.png) | 976f1dec2f5eace40e61d2755d120c4560778dd7 |
| [dialogs/before/FolderRules/artifacts/rule-editor.png](dialogs/before/FolderRules/artifacts/rule-editor.png) | b2932ba0212052392787758ba763191a73214175 |
| [dialogs/focus-preserved/FolderRules/artifacts/rule-editor.png](dialogs/focus-preserved/FolderRules/artifacts/rule-editor.png) | 976f1dec2f5eace40e61d2755d120c4560778dd7 |
| [dialogs/before/FolderRules/artifacts/rule-preview.png](dialogs/before/FolderRules/artifacts/rule-preview.png) | b2932ba0212052392787758ba763191a73214175 |
| [dialogs/corrective-serial/FolderRules/artifacts/rule-preview.png](dialogs/corrective-serial/FolderRules/artifacts/rule-preview.png) | 976f1dec2f5eace40e61d2755d120c4560778dd7 |
| [dialogs/after/SharedFolders/artifacts/owner-shared-access.png](dialogs/after/SharedFolders/artifacts/owner-shared-access.png) | b2932ba0212052392787758ba763191a73214175 |
| [dialogs/corrective-serial/SharedFolders/artifacts/owner-shared-access.png](dialogs/corrective-serial/SharedFolders/artifacts/owner-shared-access.png) | 976f1dec2f5eace40e61d2755d120c4560778dd7 |
| [dialogs/before/SourceSearch/artifacts/01-source-search-composition.png](dialogs/before/SourceSearch/artifacts/01-source-search-composition.png) | b2932ba0212052392787758ba763191a73214175 |
| [dialogs/final/SourceSearch/artifacts/01-source-search-composition.png](dialogs/final/SourceSearch/artifacts/01-source-search-composition.png) | 976f1dec2f5eace40e61d2755d120c4560778dd7 |
| [shell/before/WorkspaceDisplay/artifacts/messages-0.png](shell/before/WorkspaceDisplay/artifacts/messages-0.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/before/WorkspaceDisplay/artifacts/messages-1.png](shell/before/WorkspaceDisplay/artifacts/messages-1.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/before/WorkspaceDisplay/artifacts/messages-2.png](shell/before/WorkspaceDisplay/artifacts/messages-2.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/after/WorkspaceDisplay/artifacts/messages-0.png](shell/after/WorkspaceDisplay/artifacts/messages-0.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/after/WorkspaceDisplay/artifacts/messages-1.png](shell/after/WorkspaceDisplay/artifacts/messages-1.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/after/WorkspaceDisplay/artifacts/messages-2.png](shell/after/WorkspaceDisplay/artifacts/messages-2.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/before/Catalog/artifacts/catalog-person-type.png](shell/before/Catalog/artifacts/catalog-person-type.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/after/Catalog/artifacts/catalog-person-type.png](shell/after/Catalog/artifacts/catalog-person-type.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/after/SourceSearch/artifacts/03-saved-query-main-grid.png](shell/after/SourceSearch/artifacts/03-saved-query-main-grid.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/layouts-final/work-maximized-empty-selection.png](shell/layouts-final/work-maximized-empty-selection.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/layouts-final/work-normal.png](shell/layouts-final/work-normal.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/layouts-final/work-minimum.png](shell/layouts-final/work-minimum.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/layouts-final/document-menu.png](shell/layouts-final/document-menu.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/baseline-full-after-wait/work-normal.png](shell/baseline-full-after-wait/work-normal.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/baseline-full-after-wait/work-minimum.png](shell/baseline-full-after-wait/work-minimum.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/current-full-after-wait/work-normal.png](shell/current-full-after-wait/work-normal.png) | 9730f1e5150d80c703340c3a9cb81f14a426065d |
| [shell/current-full-after-wait/work-minimum.png](shell/current-full-after-wait/work-minimum.png) | 9730f1e5150d80c703340c3a9cb81f14a426065d |
| [shell/current-full-after-wait/work-maximized-selected.png](shell/current-full-after-wait/work-maximized-selected.png) | 9730f1e5150d80c703340c3a9cb81f14a426065d |
| [shell/native-splitter-baseline-after-wait/work-maximized-empty-selection.png](shell/native-splitter-baseline-after-wait/work-maximized-empty-selection.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/native-splitter-current-after-wait/work-maximized-empty-selection.png](shell/native-splitter-current-after-wait/work-maximized-empty-selection.png) | 9730f1e5150d80c703340c3a9cb81f14a426065d |
| [shell/layouts-popup-current/document-menu-popup.png](shell/layouts-popup-current/document-menu-popup.png) | 9730f1e5150d80c703340c3a9cb81f14a426065d |
| [shell/native-splitter-activated-baseline/manual-splitter.png](shell/native-splitter-activated-baseline/manual-splitter.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/native-splitter-activated-current/manual-splitter.png](shell/native-splitter-activated-current/manual-splitter.png) | 9730f1e5150d80c703340c3a9cb81f14a426065d |
| [shell/messages-layout-current/messages-0.png](shell/messages-layout-current/messages-0.png) | 477fc8bf52c619718d22b29fe870a3f1e7c7014b |
| [shell/messages-layout-current/messages-1.png](shell/messages-layout-current/messages-1.png) | 477fc8bf52c619718d22b29fe870a3f1e7c7014b |
| [shell/messages-layout-current/messages-2.png](shell/messages-layout-current/messages-2.png) | 477fc8bf52c619718d22b29fe870a3f1e7c7014b |
| [shell/messages-layout-current/messages-hidden.png](shell/messages-layout-current/messages-hidden.png) | 477fc8bf52c619718d22b29fe870a3f1e7c7014b |
| [shell/messages-layout-current/restored-profile.png](shell/messages-layout-current/restored-profile.png) | 477fc8bf52c619718d22b29fe870a3f1e7c7014b |
| [shell/messages-layout-current/document-menu-popup.png](shell/messages-layout-current/document-menu-popup.png) | 477fc8bf52c619718d22b29fe870a3f1e7c7014b |
| [shell/messages-layout-baseline/messages-0.png](shell/messages-layout-baseline/messages-0.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/messages-layout-baseline/messages-1.png](shell/messages-layout-baseline/messages-1.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/messages-layout-baseline/messages-2.png](shell/messages-layout-baseline/messages-2.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/messages-layout-baseline/messages-hidden.png](shell/messages-layout-baseline/messages-hidden.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/messages-layout-baseline/restored-profile.png](shell/messages-layout-baseline/restored-profile.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/messages-layout-baseline/document-menu-popup.png](shell/messages-layout-baseline/document-menu-popup.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [shell/layouts-focused-current/work-maximized-empty-selection.png](shell/layouts-focused-current/work-maximized-empty-selection.png) | 477fc8bf52c619718d22b29fe870a3f1e7c7014b |
| [shell/layouts-focused-current/work-minimum.png](shell/layouts-focused-current/work-minimum.png) | 477fc8bf52c619718d22b29fe870a3f1e7c7014b |
| [shell/layouts-focused-current/work-normal.png](shell/layouts-focused-current/work-normal.png) | 477fc8bf52c619718d22b29fe870a3f1e7c7014b |
| [shell-found-baseline/before/SourceSearch/artifacts/03-saved-query-main-grid.png](shell-found-baseline/before/SourceSearch/artifacts/03-saved-query-main-grid.png) | b2932ba0212052392787758ba763191a73214175 |
| [rule-states/baseline-states-final/idle.png](rule-states/baseline-states-final/idle.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [rule-states/baseline-states-final/busy.png](rule-states/baseline-states-final/busy.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [rule-states/baseline-states-final/chooser.png](rule-states/baseline-states-final/chooser.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [rule-states/baseline-states-final/owned-lookup.png](rule-states/baseline-states-final/owned-lookup.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [rule-states/baseline-states-final/restored.png](rule-states/baseline-states-final/restored.png) | 5e0659429fadc45292d8128a9b2d7c3cf3956ae0 |
| [rule-states/final-states/idle.png](rule-states/final-states/idle.png) | 7b2ad12ea6b607ad89b6a51b4a496a4df3a66183 |
| [rule-states/final-states/busy.png](rule-states/final-states/busy.png) | 7b2ad12ea6b607ad89b6a51b4a496a4df3a66183 |
| [rule-states/final-states/chooser.png](rule-states/final-states/chooser.png) | 7b2ad12ea6b607ad89b6a51b4a496a4df3a66183 |
| [rule-states/final-states/owned-lookup.png](rule-states/final-states/owned-lookup.png) | 7b2ad12ea6b607ad89b6a51b4a496a4df3a66183 |
| [rule-states/final-states/restored.png](rule-states/final-states/restored.png) | 7b2ad12ea6b607ad89b6a51b4a496a4df3a66183 |
| [rule-states/rule-editor-postcommit-warm/rule-editor-minimum-long-name.png](rule-states/rule-editor-postcommit-warm/rule-editor-minimum-long-name.png) | ecf855038a8e9feff814cbf0a724a796c9a9fb83 |
| [rule-states/rule-editor-postcommit-warm/rule-list-empty.png](rule-states/rule-editor-postcommit-warm/rule-list-empty.png) | ecf855038a8e9feff814cbf0a724a796c9a9fb83 |
| [rule-states/rule-editor-postcommit-warm/rule-apply-minimum-disabled.png](rule-states/rule-editor-postcommit-warm/rule-apply-minimum-disabled.png) | ecf855038a8e9feff814cbf0a724a796c9a9fb83 |
| [rule-states/rule-editor-postcommit-warm/rule-apply-minimum-preview.png](rule-states/rule-editor-postcommit-warm/rule-apply-minimum-preview.png) | ecf855038a8e9feff814cbf0a724a796c9a9fb83 |

Reproduction: tools/validation/ui-parity/Test-RuleEditorStates.ps1 and Test-AssignedLayouts.ps1
(artifact name rule-editor-* selects the focused group); tools/validation/combined/Invoke-CombinedGui.ps1 -Only FolderRules.
Only use an admitted synthetic stand for Properties; current guard failure is retained in receipts/.
