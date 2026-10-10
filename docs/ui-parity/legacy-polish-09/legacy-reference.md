# Legacy reference qualification

Legacy checkout `C:\docView_migration\docView_old`, verified commit **cda8bc4eb27e7c72189ed40781b1d10cbebf1537**. Legacy files are read-only. **SOURCE_REFERENCE**, legacy runtime **NOT_RUN**. There is no claimed paired native WinForms/WPF runtime comparison.

Source references used for action sizes, resources and dialog layout:

- `Kesco.Lib.Win.Document/Dialogs/AddDBDocDialog.Designer.cs`: buttonOK/buttonCancel Size87×27 (source lines72/84), resource application and cancellation semantics. Font is inherited; do not infer an explicit Font declaration in that designer. Existing legacy font mapping uses MS Sans Serif8.25pt → Microsoft Sans Serif11DIP.
- `Kesco.Lib.Win.Document/Dialogs/SavePartDialog.cs` and localized `.resx`: page-selection text/range and confirmation semantics.
- `Kesco.Lib.Win.Document/Dialogs/PrintDialogs/DocPrintDialog.Designer.cs`: print settings, groups and standard dialog actions.
- `Kesco.Lib.Win.Document/Select/SelectPrintingFormDialog.Designer.cs`: printing-form chooser reference; B prepared an A-owned host patch rather than editing the host.
- `Kesco.App.Win.DocView/Settings/SettingsMessagesAndConfirmsDialog.Designer.cs` and `SettingsLinkShowDialog.Designer.cs`: settings grouping/action order. LanguageDialog references use its resources; no claim to a nonexistent LanguageDialog.Designer.cs.
- Existing `docs/ui-parity/window-inventory.csv`, `legacy-reference-map.md`, editor source manifest and `unification-2026-10-08/inventory.csv` supply per-form designer/resource mappings and known explicit deviations. Their old runtime PASS labels are not imported as acceptance of this product.

The147-path inventory identifies each current source blob and the baseline blob. Exact unchanged source is evidence of unchanged implementation, not independent visual or functional acceptance. Asset paths remain unchanged. Existing DIV052 movable25/75 split, persisted settings, icon routes and accepted layout deviations are preserved. New windows without a direct legacy class use the related source dialog family and explicit current behavior contracts, not invented pixel-identical counterparts.

All reported fixes were viewed on actual production WPF constructors with synthetic ports before and after. Early before captures were staged: the target view had not yet been edited, but later before runs could include previously edited common rounding helpers. They are evidence of the observed target defect, not a claim that every early executable has the clean baseline binary hash. The final23-run core matrix is pinned separately to clean product0dd9fa3; the four supplemental runs use tool3726565 with an identical src tree and separately recorded loaded assembly hashes.
