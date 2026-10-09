# A B19/B20 — preserved integration checkpoint, revision24

Coordinator boundary commit: `33871b18d9dc2e036feebcfd428a0509d7783dd9`.
Preserved development checkpoint: `3f39d5211eb03cda5737e40520dad4e316c51feb`.
Product base: `0c9df0a4fbce1d2b2d5b133edc0ca259cd100c40`. All deltas below
were already local before revision24; they are retained, not reverted or reapplied
over B's moving ref. This is a development checkpoint, not final acceptance.

| Existing B-owned file | Preserved A members / contract | Integration obligation |
| --- | --- | --- |
| `src/DocView.Presentation.Wpf/Program.cs` | Creates `OperatorLanguageViewModel` from SQL only in native composition, explicit in-memory store in demo; owns `DesktopLanguagePresentation`; wraps native display store with read-only legacy layout import; passes optional language model to MainWindow | Keep SQL/demo separation and dispose the presentation scope; no simulator fallback in native |
| `src/DocView.Presentation.Wpf/MainWindow/MainWindow.cs` | Last optional constructor parameter `OperatorLanguageViewModel? language = null`; stores model; remembers last non-minimized window state; async close joins language child/model before workspace disposal | Preserve existing callers, child close ordering and B functional callbacks |
| `src/DocView.Presentation.Wpf/MainWindow/MainWindow.Startup.cs` | Reloads confirmed language after local display initialization, before catalog initialization | Do not turn a failed read into a language write or move SQL onto UI thread |
| `src/DocView.Presentation.Wpf/MainWindow/MainWindow.Display.cs` | Optional validated normal/DIP window placement, restored if visible; close captures current/restore bounds and remembered maximize state | Keep old profile compatibility; invalid/future profile write protection is still under A review |
| `src/DocView.Presentation.Wpf/MainWindow/MainWindow.Layout.cs` | Adds `Menu.Language`; absent message model has disabled command rather than empty callback; empty top-level groups disabled | `Menu.MessageSettings` remains A DEP-A19; future wiring supplied by separate extension/contract, not competing direct edits |
| `src/DocView.Presentation.Core/Archive/ArchiveShellViewModel.cs` | Raises finite registration capacity 64→128; selection/busy/native capability predicates for archive output, print, mail/history, navigation | Predicates are preliminary and need B's context/output changes; do not treat these as remediation acceptance |

New A-owned MainWindow partial `MainWindow.Language.cs` contains only language
window lifetime and model observation. New B19 extensions will not override B's
functional methods. Other A edits (preferences, original SQL text executor port,
annotation numeric culture, publisher/preflight) remain A scope.
The newer language model exposes `UiLanguage` (last supported confirmed language)
and `RequiresReload`; failed/unconfirmed persistence blocks another Apply until
an authoritative read. An unavailable mapping never reinterprets existing numeric
drafts. New `MainWindow.PreferenceState.cs` exposes only the read-only profile
write status to owned settings views; corrupt/future profiles remain untouched.

Outstanding checkpoint checks: strict static-caption opt-in, unknown-profile
preservation, complete global MessageSettings, current GUI checks and actual
release package/preflight. Earlier successful focused checks do not verify all
checkpoint changes. No B01–B18 finding or B20 mandatory gate is closed here.
No protected user file, other checkout, legacy source or shared Guard was changed.

Coordinator should integrate reviewed exact A commits, never a moving A/B ref.
Final A report will identify validated product commit/tree and package hashes.

## Independent additions after the boundary update

`MainWindow.MessageSettings.cs` is a new DEP-A19 partial, not an edit of B's
existing methods. Existing native/demo language sources optionally implement
`IOperatorMessagePreferences`; `OperatorLanguageViewModel.MessageSettings` owns
their message model. The already installed dispatcher presentation scope attaches
the settings command on MainWindow Loaded only if its command is absent.
No new direct Program/MainWindow existing-file edits are needed. The language
owner cancels/joins message I/O on shutdown. The new child owns its draft and
subscriptions, restores focus on close. `MessageReadViewModel.ApplyPreferences`
invalidates obsolete waiting and protects against a late startup read; accepted
marks/history are preserved.

Connected controls: ReadTimeout and GotoNext. Typed original fields available
to B consumers: NotifyMessage, DeleteConfirm, MessageOnEndSign and ReadOnEndWork.
B can observe confirmed settings through `MessageSettingsViewModel.Changed` and
immutable `Current`, preserving owner lifetime; no SQL in views or invented actions.
Current A command predicates still need reviewed B context integration. Static
captions now require explicit opt-in; unmarked SQL/user text is never translated
by string equality alone. This handoff does not claim complete B19/B20 acceptance.

## B19 independent-window follow-up

`DocumentWindow.Preferences.cs` restores the optional local subwindow placement,
applies geometry immediately, cancels obsolete owned passive reads through one
LatestOperation and drains them on close. The existing
`DocumentWindow.cs` (not B's reserved `DocumentWindow.Actions.cs`) connects those
owned operations; actions/callbacks are untouched. New MainWindow preference
partial lends only the existing display owner. Existing open windows do not follow
another child's layout. Native first launch reads two known General registry keys
without writes; Version1 JSON gains an optional validated placement field.

Typed column metadata has in-place RU/EN/ET caption notifications. Width binding
captures the draft culture; source-known main headers are marked through the new
A partial, without edits of B's existing MainWindow files. Source/product changes
after the user's self-contained RC are separate: that sealed RC remains bb2640f.

Both old one-argument message-position/visibility APIs are preserved. The new
owner-phase overloads carry only a passive-read cancellation token. Source review
found and removed a UI wait behind an old provider read; the regression uses a
cancellation-ignoring reader, proves immediate layout/latest rows and unchanged
viewport.98 focused tests and latest WPF build pass; latest follow-up is not in
either already-sealed package. Subsequent a338468 developer GUI verified normal
demo child placement/close/reopen; this does not verify native passive SQL reads.

## Legacy columns and live sort-header locale follow-up

New Application `LegacyDocumentListProfile` translates known initialized legacy
DocGrid styles/fields to existing typed snapshots. Infrastructure's existing native
legacy display adapter now reads those known HKCU styles only when JSON is absent.
It never writes legacy registry, captions, raw SQL ordering or authorization state.
FoundQuery shares original FoundStyle on import; subsequent new profiles remain
independent. Present JSON keeps precedence including explicit corrupt/future failure.

New `MainWindow.ColumnLanguage.cs` owns HeaderProperty observers; the existing
A presentation scope connects/disposes them. No new edits of B's existing
MainWindow methods/Program/43 roots. B's ApplyDisplayProfile may continue assigning
canonical RU metadata plus [priority]; the observer retains the confirmed locale
and priority, leaving functional sorting/context unchanged. Bound/unknown headers
are excluded. Portable strict-recognition tests and an extended actual GUI case
cover the discovered reset. Do not infer full B19 locale/runtime acceptance from
the portable tests or previously sealed package pins.

`PreviewViewModel.Preferences.cs` and `ThumbnailPreferenceBinding` now connect the
original ShowPagesPanel bool without changing existing command/renderer methods.
New own MainWindow/DocumentWindow partials borrow the current display owner;
the A presentation scope attaches/detaches them. Main adopts the loaded snapshot
on the first ready workspace notification, children once on Loaded. Optional
Version1 JSON field defaults true for old files; invalid/future JSON write protection
is preserved. No new direct edits of B's existing Program/MainWindow/43 roots.
Captures use the existing coalescing save queue; other open windows are untouched.
No-image suppression and full-page/thumbnail caches remain the original contracts.

09.10.2026 user steering: further publication builds are deferred. The existing
bb2640f user ZIP and 4fdb22f private-runtime package keep their exact pins. Current
GUI validation can use ordinary Release output with explicit installed-runtime
scope; it must not claim a new self-contained package or clean-machine acceptance.

Current product checkpoint: f50ae2dcbf0961f31c6bd6c5f5b4e274bcb6b2b5, tree
2647fb476a1ceb50c26f5d487e8591514ffb6a15. Latest49 targeted tests and WPF build
pass. Actual developer-build thumbnail-only GUI passed20 assertions: child hide,
unchanged page/frame and parent pane, normal owned-HWND close, next child restores
hidden preference, toggle/close and main exit. Earlier a338468 developer GUI passed
settings defaults/Cancel/Escape, RU/EN/ET, sorted-title locale/priority, Columns Escape
and independent child placement. Exact commands/private artifacts/first probe
errors are in the adjacent audit; no native settings/write or new package claim.

## B19 link display settings

New own `MainWindow.LinkPreferences.cs` adds Menu.LinkSettings only when absent,
via the existing shell command registry, and initializes typed defaults after the
local display is ready. It does not replace any existing B handler or edit Program/
existing MainWindow/43 paths. The presentation scope owns admission/unsubscription.
The settings window has no I/O/worker/async-close task: Cancel/X/defaults are draft
only; Apply uses the borrowed bounded local save owner, rejects main shutdown.

Application optional `WorkspaceDisplayPreferences.Links` retains old Version1
files and the original two-argument constructor/two-value Deconstruct. Infrastructure
reads only LinkMode/LinkSort/OldLinkCount from the existing current-user Document
registry folder if JSON is absent. No registry writes or native settings/SQL writes.
Unknown/future JSON remains byte identical after window-local changes.

Core adds `WorkspaceDisplayViewModel.SetLinkPreferences` and new Catalog partial
`ConfigureLinkDisplayPreferences`. The only existing CatalogViewModel.cs edit is
CreateLinkPopup's null-default selection: use the new captured typed defaults instead
of constructing source defaults in every popup; explicit preferences still win.
This file is outside revision24's43 reserved existing paths. Existing signatures
and popup queue/lifetime are unchanged; open popups are not reloaded/cancelled.
SQL reader, source relation mutation handlers and authorization remain untouched.
LinkMode retains imported state but its control is disabled (DIV-158 records the
source no-op); threshold/sort use existing source provider semantics.

Link-settings product pin: d6e39608cfbe79c6836d4619fef9f05e4da9e367 / tree
0fa635c30a7dd880f5d7a0c15448304b8b493e57.45 targeted tests and WPF Release
build pass. Actual developer GUI45 assertions passed scoped defaults/Cancel/Apply/
reopen/defaults Cancel/Escape and RU/EN/ET settings labels, installed runtime/demo
only; normal main/owned-tree exit, pipes drained and unique mutex returned.
No new publication; final domain/native/full B19/B20 gates remain open.

## Revision26/SOURCE-02 mandatory handoff

Revision27 adds [STARTUP-SPLASH-01 presenter/resource handoff](startup-splash-handoff.md).
Actual isolated WPF lifecycle proof is available; shared startup/IPC activation and
real SQL startup remain B's required integration gates. New publication is deferred.

[DB resolver/factories and SQL diagnostic/logging contracts](new-mandatory-contracts-handoff.md)
acknowledge all three new coordinator commits. Actual implementation and targeted
checks are pinned in the current audit. B owns consumer routing, SQL boundary
publication and shared Program/MainWindow presenter lifetime. These are required
integration gates; earlier issued packages retain their old source identities.

## Load/viewport/operator continuation (product4019dd2)

New `MainWindow.LoadPreferences.cs`/`DocumentWindow.LoadPreferences.cs` borrow the
existing display owner and attach once after ready/Loaded. `DocumentLoadSettingsDraft`
merges confirmed defaults with latest layout so concurrent window geometry/columns
are retained. Cancel/defaults remain draft-only. Source load order, ShowWeb default,
ShowNoteBar and independent main/child placement use optional existing Version1
JSON fields and readonly first-launch import. No reserved B43 files were edited.

`PreviewViewModel.RunContentSelectionAsync(imagePhase,messagePhase,isCurrent)`
awaits the chosen first phase and admits second only when still current. A connected
current Work `ArchiveViewModel` and `DocumentWindowViewModel` initial selection;
refresh-notification concurrency remains unchanged. B must connect the **same**
contract in reserved `ArchiveWorkspaceViewModel` non-Work selection, preserving
selection revision/token/close/transition checks; no competing wrapper/callback.

Main LastViewport stores only successful actual image metadata including both
modified/saved revision stamps, bytes/page/rotation/resolution/normalized scroll.
Matches current already authorized selected image; no auto-open/context selection.
A dedicated scroll-capture event does not raise generic render invalidation.
Local window viewport wins, children do not persist or adopt main last viewport.
ShowWeb persists only after existing transition guard confirms explicit switching;
profile initialization does not start IO, cancel requests or overwrite selected eform.

New annotation toolbar partial reuses existing crop/annotation dialog/command guard;
ShowNoteBar affects command visibility only. It retains bounded controls/commands
across Unloaded/reload and detaches subscriptions. Existing R00 editor handlers,
renderer, save/output/IPC/cache code are untouched. Actual toolbar GUI acceptance
is tracked separately from portable preference tests.

Native SqlFaxPreferenceStore uses existing vwНастройки's two original bit fields;
FaxSettingsViewModel owns read/save/deadline/cancel/uncertain-reread and an owned
FaxSettingsWindow is ready. B supplies actual fax-filter consumer and command
admission. SqlWorkflowPreferenceStore exposes original barcode-multi/mailing-order/
news/folder-refresh/printer fields, original view updates only. Nullable refresh
means original 'do not assign' sentinel; no default DB write. Local PersonMessage/
CatchBarcode are readonly imported original General settings. B owns actual IPC,
mailing/news/print/folder timer use. Native/demo stores explicit, never fallback.
