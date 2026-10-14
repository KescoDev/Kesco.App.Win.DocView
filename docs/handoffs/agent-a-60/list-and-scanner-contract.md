# A60 shared list/scanner contract

Base `7b719d36` (product `6e94865c`); A owns the common list hosts under parallel60. B's menu composition must use immutable selected document IDs/file identities and the existing selection context. A supplies row selection; B must not add a second cell/right-click selection implementation.

Reusable helper: `DocumentRowSelection60.Apply(DataGrid)` for read-only document/file grids. Full-row click, Ctrl/Shift, vertical keyboard navigation and right-click of an unselected row use one row cursor/anchor. A right-click on an already selected row retains multi-selection. Editable grids and interactive row controls keep their own input.

Additional explicit A row-host paths: `src/DocView.Presentation.Wpf/DocumentSave/DocumentSaveTargetWindow.cs` and `src/DocView.Presentation.Wpf/Preferences/LegacyLaunchChoiceWindow.cs` (only installing the row helper on the existing read-only target/image/document pickers; no save/launch authority or workflow change). Other installations: DocumentGridPresentation (main Work/Found/catalog/shared/files and Incoming), FoundSearchWindow, SearchDocumentPickerWindow and SimilarDocumentsWindow. DocumentLinksWindow and DocumentWorkWindow use ListBox item selection rather than DataGrid cells. Output grids with editable name/page-range/checkbox columns, properties/rights/lookup/settings tables and electronic-form contract/type choices are outside the read-only document/file-list contract.

Scanner folder roots/children are directory identities. Expanding only changes expansion; selection chooses immediate files. Configured roots load directory metadata before expansion; multiple sources retain independent captions and paths. Menus should capture `LocalFileNavigationNode.FullPath` from the selected context, never derive a path from a displayed caption.

No Browser/ElectronicForms/menu composition changes are part of A60. Exact menu module/hooks patches from B are applied by A to these common host files.
