# A60 shared list/scanner contract

Base `7b719d36` (product `6e94865c`); A owns the common list hosts under parallel60. B's menu composition must use immutable selected document IDs/file identities and the existing selection context. A supplies row selection; B must not add a second cell/right-click selection implementation.

Reusable helper: `DocumentRowSelection60.Apply(DataGrid)` for read-only document/file grids. Full-row click, Ctrl/Shift, vertical keyboard navigation and right-click of an unselected row use one row cursor/anchor. A right-click on an already selected row retains multi-selection. Editable grids and interactive row controls keep their own input.

Additional explicit A row-host paths: `src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveTargetWindow.cs` and `src/DocView.Presentation.Wpf/Preferences/LegacyLaunchChoiceWindow.cs` (only installing the row helper on the existing read-only target/image/document pickers; no save/launch authority or workflow change). Other installations: DocumentGridPresentation (main Work/Found/catalog/shared/files and Incoming), FoundSearchWindow, SearchDocumentPickerWindow and SimilarDocumentsWindow. DocumentLinksWindow and DocumentWorkWindow use ListBox item selection rather than DataGrid cells. Output grids with editable name/page-range/checkbox columns, properties/rights/lookup/settings tables and electronic-form contract/type choices are outside the read-only document/file-list contract.

Scanner folder roots/children are directory identities. Expanding only changes expansion; selection chooses immediate files. Configured roots load directory metadata before expansion; multiple sources retain independent captions and paths. Menus should capture `LocalFileNavigationNode.FullPath` from the selected context, never derive a path from a displayed caption.

No Browser/ElectronicForms/menu composition changes are part of A60. Exact menu module/hooks patches from B are applied by A to these common host files.

## Final A checkpoint

Source/helper pin `83ebb9266d6c0955149f2a9af635833701fb4336`, tree `1cb4c7c869b75d277f0f82ebdce939245c24013e`. Scanner discovery is eagerly started with its own joined startup task; it does not hold main workspace readiness. Directory metadata reconciliation does not turn an automatic parent selection into a new folder command.

Managed/Native focused tests: 106/106 each; actual WPF Legacy/Light/Dark: 35 checks each. Detailed proof/limits: `docs/audits/agent-a-scanner-rotation-row-60-2026-10-14/report.md` and `report.json`. **STAND_RELEASED**, all own check processes drained and session mutexes returned. No menu hook patch delivered at this checkpoint; no B product files imported. A independent work is complete and awaits coordinator review/any exact hook handoff.
