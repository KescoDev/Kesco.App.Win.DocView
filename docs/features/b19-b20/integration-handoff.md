# A B19/B20 — preserved integration checkpoint, revision24

Coordinator boundary commit: `33871b18d9dc2e036feebcfd428a0509d7783dd9`.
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

Outstanding checkpoint checks: strict static-caption opt-in, unknown-profile
preservation, complete global MessageSettings, current GUI checks and actual
release package/preflight. Earlier successful focused checks do not verify all
checkpoint changes. No B01–B18 finding or B20 mandatory gate is closed here.
No protected user file, other checkout, legacy source or shared Guard was changed.

Coordinator should integrate reviewed exact A commits, never a moving A/B ref.
Final A report will identify validated product commit/tree and package hashes.
