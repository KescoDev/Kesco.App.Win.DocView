# Archive / shared Email–Disk implementation checkpoint

Source pins: [frozen manifest](output-archive-source-freeze-2026-10-27.json).
This checkpoint is source work awaiting the root's coordinated Native build,
actual screen captures, geometry comparison and behavior matrix. It declares
neither visual parity nor native save/mail/SQL acceptance. GUI A65 stays deferred.

`DocumentSaveWindow` now contains the actual PersonBlock input, bounded recent
suggestions, Find, full-directory chooser and explicit Remove. The existing
`SearchPersonEditorViewModel` owns latest-read cancellation and serialized explicit
recent-use writes; `PagedSaveDirectoryViewModel` creates that controller through
the existing browser. Highlighting a selected-person row no longer changes the
document draft. Explicit removal changes only highlighted identities; other IDs
and their order survive name-page refresh. The window drains hints, choices and
the owned picker before closing. Source measured initial typography/geometry
and native A65 review/save commands remain in the same actual window.
Duplicate choices already present in the actual save draft skip recent-use
writes, matching `PersonBlock.AddPersonToList`'s `AddPerson` guard. The full
chooser remembers only newly added accepted IDs. Ctrl+C and the source copy-name
context menu copy one highlighted display caption without changing membership.
Explicit known captions take precedence over unresolved list placeholders;
initial read-only name resolution explicitly publishes its current captions.
The default OK action uses `IsDefault`; person-input Enter is handled by Find.
The calendar's bubbling KeyDown handler runs after Calendar selection processing
and consumes Enter before the owner's default action.

The single `ImageOutputWindow` now starts in Editing, carries the document-list
caption and the measured split/client margins, and uses the source Disk rows:
download, clickable path, reason and borderless attachment area. Escape/close
still cancel/drain; unsolicited visible Cancel/overwrite controls were removed.
Email retains the same body/editor with its recipient/subject header and the
original 16×16 clip resource. Disk local-file import remains available through
the tree context menu when the existing `AllowLocalFiles` entry enables it.

The actual shared `OutputEditorChrome` supplies both live and unavailable states.
Unavailable state disables those same controls and shows the blank thumbnail
and page panes. No editor/worker/source admission is fabricated. The settings
header wraps as in legacy; the view commands use one native WPF toolbar with
overflow. Source annotation/stamp captions and compact selectors are restored.
The existing Preserve-color choice remains explicit because it represents a
different existing output contract from a color conversion; it is not silently
mapped to a conversion. That extra choice needs classification in the runtime
matrix. The constant source “Имя документа” command opens an owned detached name
editor with reset-to-automatic and cancel; it updates the row name only after
acceptance. Identity grouping remains `DocumentIdentity`, independent of names.
The current row's hidden parameters-name input is synchronized under a view
guard after accepted rename, so opening the parameters menu cannot expose a
stale name or write it backward over the accepted row name.

The former additional parameter rows are reachable from the editor's genuine
image-parameters context menu. This preserves A64 page membership and cross-image
Apply contracts while avoiding extra rows absent from the baseline. Their menu
entry and live Apply/selection behavior require the root's populated-state
checks; this checkpoint does not treat an empty editor as that proof. The HTML
editor implementation and its round-trip contract were not changed.

`ArchiveInitialFixture` still has no SQL/native/save/review authority. Its
authored persons 66001/66002 now support product Find/FindAll/Remove interaction;
recent-choice writes are counted in memory. They are explicitly **not** actual
operator/recent-history/rights acceptance. Initial source length/SHA and denied
effect counters remain checked. The old README statement that all directory
operations are denied is superseded only for these synthetic person operations.

The original `clip.bmp` was exported losslessly. Dimensions and all 256 decoded
RGBA values match; [icon provenance](../../../src/DocView.Presentation.Wpf/Assets/Icons/output-parity-manifest.json)
records both hashes. No source/binary equivalence is inferred.

Legacy Email remains blocked on real owned LDAP/Autodiscover/EWS identity facts.
The constructor still initializes `GetExchangeService()` before its body and
unconditionally discovers `AllAllowedMailBoxes`; no supported offline/test
configuration gate was found in those source paths. The existing
[startup assessment](legacy-email-initial-startup-assessment.json) remains
applicable. No LDAP/HTTP/EWS/SQL/GUI execution was performed for this assessment.
The rewritten Email fixture and genuine Disk baseline cannot substitute for a
legacy Email capture.

Validation at this freeze: `git diff --check` passed. Build and actual GUI results
must be attached by the root against these pins or a superseding manifest.
