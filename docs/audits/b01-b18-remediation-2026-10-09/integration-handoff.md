# Integration handoff — work in progress

R04a changes existing native Save consumers and corresponding Save/Rendition windows; adds `PagedSaveDirectoryViewModel`, `OwnedSaveDirectoryPicker`, the directories partial, focused tests and a private actual-window proof. Implementation commit `b49acf19c5541a1eb195d1ca48516b4c11235857`, tree `5f9353d3fa16bd41738bdcd856098391a6d7a43c`;16 changed paths. This is not the final merge-validation candidate.

R00 integration is immediate: Program passes its existing `CatalogBrowser` to `NativeDocumentSaveDesktop` instead of the raw lookup reader. All five native review consumers pass the same existing typed directory controller. Constructor additions are optional for existing explicit simulator views. No A-owned settings/global UI/packaging or shared control contract changes are required. Coordinator must preserve any prior A Program edits when integrating exact pins; no moving A ref is merged here.

DB-pattern proof: no persistence source changes. Type selection uses existing `ITypeLookupReader`; name reads call bounded `ReadTypeNamesAsync`, selected person names call `ISearchPersonDirectory.ReadSearchPersonNamesAsync`, storage uses existing original `IStorageLookupReader` hierarchy/selected-route operations. The old empty-filter full catalog loop is deleted. No save transaction/target/column/procedure mutation is altered, and no picker grants authority. Native save/recovery contracts retain their original guards.

Protected user blob remains `abf9a00dd0f61be53ee2f8530d805368d6b83e76`; experiments are untouched. Runtime proof is an actual WPF HWND with synthetic read/default ports; it never invokes native Save. Real ordinary-operator/domain route acceptance remains separately identified.
