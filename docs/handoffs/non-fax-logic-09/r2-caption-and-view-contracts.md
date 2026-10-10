# R2 first implementation checkpoint — A, not final acceptance

The seven original A patches are applied/adapted in A's working branch. Do not import a moving A ref or the cancelled integration merge. Coordinator must pin the published implementation commit before narrow transfer. Remaining native SavePart retention and administrative stamp work are still implementation tasks, not external gates.

Static RU caption keys for B's UiTextCatalog (A does not edit that catalog):

| UIA ID | Exact source key |
| --- | --- |
| Menu.ScannerAdd | Сканировать в текущий документ… |
| Menu.ResetColumns | Сбросить колонки… |
| Menu.LegacyHelp | Справка… |
| Editor.Menu.ZoomSelection | Масштаб по выделению |
| Editor.Menu.SaveFragment | Сохранить выделенный фрагмент… |

Main menu keys are admitted in KnownMainMenuCaptions; the two editor keys are explicitly marked. No provider/document/status data is added to the caption catalog. Normal translations remain B's responsibility.

DocumentEditorSurface/DocumentEditorWindow append the optional typed nativeSelectionSave delegate. Both embedded and child runtime composition pass it. Existing constructor arguments/callbacks retain their order. Actual registered context-menu automation invokes zoom and fragment save against a captured current page/frame/revision; a new render-frame intentionally invalidates the previous rectangle and requires a fresh selection.

AcquisitionTarget.ImageId is now nullable: a captured existing imageless document has null, never 0 or a placeholder. Existing positive-image captures serialize identically; IsValidUnsignedTarget is JsonIgnore. Both acquisition admission and recovery fingerprint validation accept only positive document/context, absent-or-positive image and unsigned target. Native review still compares the full captured property/content baseline before NewImage; first image requests MakeMain. No new SQL statement or write target was introduced.

## H04 reproduction without shared SaveGui/fax construction

DocumentSaveStandWindow appends optional IDocumentSaveStandInteraction nonFaxFixture. When supplied, the constructor uses that controlled fixture, does not construct DocumentSaveStandDesktop, does not auto-initialize on Loaded, and omits OpenFax/SaveFax buttons. Normal callers retain the original default behavior. The caller supplies private recording/read-only ports and ownership; window closure joins PrepareShutdownAsync and disposes the fixture once.

Reproduction: guarded Invoke-RuntimeSettingsProof.ps1 -Case Build with a new TEMP artifact, then -Case NonFaxStandRoot with another new TEMP artifact and the freshly built proof exe SHA256. The probe instantiates the actual compiled root, renders normal/minimum native-96-DPI views, verifies zero initialization/write/fax calls, and observes one shutdown review/disposal. Raw PNGs remain in TEMP. This is a read-only construction proof, not acceptance of live stand mutations.

## Single-instance and independent runners

Production route no longer includes deploymentRoot: SID + SessionId + stable Kesco.DocView identity. Helpers must explicitly use --demo --synthetic-invocation <32-hex-guid> (or another exact supported synthetic mode). A --demo prefix alone no longer bypasses election. Do not start old synthetic GUI runners without updating their explicit invocation argument. Never test by acquiring the production route or cleaning another instance.

Typed console ABI/producer integration awaits B's pinned contract and coordinator-authorized narrow transfer. No reflection/stub console or second logging policy is introduced. CONSOLE-RAW-01 applies to the eventual interactive console projection; file/export/Git remain protected.
