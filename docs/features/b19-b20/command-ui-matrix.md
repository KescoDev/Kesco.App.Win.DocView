# B19 command/UI matrix

Task aa25842, product base0c9df0a. Exactly80 source registrations from legacy Forms/MainFormDialog.cs. Source mapping is not runtime/production acceptance. Missing B01–B18 workflows go to coordinator/B; B19 settings gaps remain owned by A. Legacy hotkeys include global Ctrl+F8 and F1 (HotKeys.cs), main shortcuts and child context commands; IPC/browser lifetimes retain their existing ports.

| Legacy command | Legacy line | Current source boundary | Status / gate |
|---|---:|---|---|
| ShowWeb | 958 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| ShowMessage | 965 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| Save | 970 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| Print | 976 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| PrintDoc | 981 | Existing stage contract + command consumer | GATE_B01_B18: exact full workflow/UI wiring must be audited, no empty action |
| OpenFolder | 991 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| Zoom | 996 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| ZoomIn | 1000 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| ZoomOut | 1004 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| Selection | 1008 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| ZoomSelection | 1012 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| SaveSelected | 1016 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| SaveSelectedAsStamp | 1020 | Existing stage contract + command consumer | GATE_B01_B18: exact full workflow/UI wiring must be audited, no empty action |
| Columns | 1024 | DocumentColumnsViewModel / WorkspaceDisplayTests | SOURCE_MAPPED; detached draft, cancel/reset/atomic roundtrip |
| ResetColumns | 1028 | DocumentColumnsViewModel / WorkspaceDisplayTests | SOURCE_MAPPED; detached draft, cancel/reset/atomic roundtrip |
| PageBack | 1031 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| PageForward | 1035 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| RotateCW | 1039 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| RotateCCW | 1043 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| Refresh | 1047 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| RefreshDocs | 1051 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| RefreshWorkFolders | 1054 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| SendMessage | 1059 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| RefreshInfo | 1064 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| SendEmail | 1067 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| SaveToDisk | 1075 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| DocProperties | 1083 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| DocProperties_DBDoc | 1087 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| SaveToDB | 1090 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| Search | 1093 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| FindID | 1097 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| SettingsMessages | 1101 | MainWindow.MessageSettings / MessageSettingsViewModel / MessageSettingsWindow | GLOBAL_SETTINGS_IMPLEMENTED: original typed SQL fields; active ReadTimeout/GotoNext, other B consumers DEP-A19. Defaults/Cancel/Escape/RU-EN-ET developer and earlier published demo checks; native operator fixture remains gate |
| SettingsFaxes | 1105 | FaxSettingsViewModel/Window; SqlFaxPreferenceStore | Typed original2-field settings and owned UI ready; B actual fax consumer/admission remains gate. No active empty main command |
| SettingsMailingLists | 1109 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| SettingsDocumentLoad | 1113 | DocumentLoadSettingsDraft/Window; new own MainWindow.LoadPreferences | Implemented detached defaults/Cancel/Apply/roundtrip/RU-EN-ET; source-order and saved viewport contracts verified. Current Work/child binding, B non-Work navigation gate; exact GUI result in audit |
| SettingsGroupOrder | 1117 | CatalogPreferences / CatalogSettingsBoundaryTests | SOURCE_MAPPED; original settings update, UI runtime pending |
| MarkReadMessages | 1121 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| SetMarkerTiffAnnotation | 1124 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| SetFrameTiffAnnotation | 1128 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| SetSimpleTextTiffAnnotation | 1132 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| SetTextWithBackgroundTiffAnnotation | 1136 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| ShowAllTiffAnnotations | 1140 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| HideAllTiffAnnotations | 1144 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| ShowCurrentUserTiffAnnotationsOnly | 1148 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| SetStamp | 1152 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| SetDSP | 1156 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| Links | 1160 | Archive.Links / CatalogViewModel.CreateLinkPopup / DocumentLinkPopupViewModel / DocumentLinksWindow | Source popup controller and typed threshold/sort defaults implemented; owned detached B19 link settings entry. Captured previous popup and explicit caller override retain their settings; provider grouping/manual order checked with simulation, native popup runtime remains gate |
| GotoCatalog | 1164 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| GotoFind | 1168 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| GotoWorkFolder | 1172 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| GotoScaner | 1176 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| GotoFaxIn | 1180 | NativeFaxDesktop / FaxViewModel | SOURCE_MAP_REVIEW; real folder/device gate |
| NewWindow | 1182 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| Return | 1184 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| Reprint | 1185 | Existing stage contract + command consumer | GATE_B01_B18: exact full workflow/UI wiring must be audited, no empty action |
| SettingsFilter | 1188 | CatalogPreferences / CatalogSettingsBoundaryTests | SOURCE_MAPPED; original settings update, UI runtime pending |
| SettingsFolder | 1190 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| SavePart | 1196 | Existing stage contract + command consumer | GATE_B01_B18: exact full workflow/UI wiring must be audited, no empty action |
| PageMoveForward | 1201 | Existing stage contract + command consumer | GATE_B01_B18: exact full workflow/UI wiring must be audited, no empty action |
| PageMoveBack | 1205 | Existing stage contract + command consumer | GATE_B01_B18: exact full workflow/UI wiring must be audited, no empty action |
| FaxDescriptionEdit | 1209 | NativeFaxDesktop / FaxViewModel | SOURCE_MAP_REVIEW; real folder/device gate |
| FaxToSpam | 1213 | NativeFaxDesktop / FaxViewModel | SOURCE_MAP_REVIEW; real folder/device gate |
| LinkDoc | 1217 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| RefreshLinks | 1221 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| AddDocData | 1224 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| SelectPersonFolder | 1228 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| AddEForm | 1231 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| DeleteDoc | 1235 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| ScanCurrentDocument | 1239 | Existing stage contract + command consumer | GATE_B01_B18: exact full workflow/UI wiring must be audited, no empty action |
| AddImageCurrentDoc | 1243 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| AddToWork | 1247 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| WorkPlaces | 1251 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| EndWork | 1255 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| DeleteFromFound | 1259 | Existing stage contract + command consumer | GATE_B01_B18: exact full workflow/UI wiring must be audited, no empty action |
| Exit | 1263 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| SettingsScaner | 1266 | local CatchBarcode and operator WorkflowPreferences | Original barcode/launch settings typed and preserved; B IPC/launch consumer remains gate. WIA separate opt-in, no new empty action |
| Help | 1270 | Existing stage contract + command consumer | GATE_B01_B18: exact full workflow/UI wiring must be audited, no empty action |
| DeletePart | 1274 | DocumentEditorViewModel / DocumentEditorSurface | EDITOR_CONTEXT_SOURCE; current image, rights, busy, page/frame required; scoped runtime pending |
| Undo | 1278 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |
| Redo | 1282 | MainWindow / ArchiveShell / feature ports | SOURCE_MAP_REVIEW; exact runtime pending |

Additional current entries: Menu.Language (owned SID language settings), InfoGrid placement0/1/2, shared folders/grants, incoming/scanner/fax sources, mail history, native recovery, archive/local output. The finite command registry is bounded128; menu/toolbar/context/keyboard share the same ICommand where wired. NewWindow uses the registered command for Ctrl+W; refresh/search/group/filter/send/history use their toolbar commands. Empty groups and unavailable callbacks are disabled.

Selection policy: None/no context rejects native selected-document flows; no selection rejects archive output/mail/print/history; archive output is1..16 selected IDs; print/history require an actual selected image. SQL rights and versions are checked again by existing workflows. Document/group/annotation commands stay in their owning editor context. No metadata row here proves parity of an untested workflow.
