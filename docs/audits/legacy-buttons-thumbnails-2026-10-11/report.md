# Legacy buttons and thumbnail panels

User-directed visual follow-up in `codex/agent-a-native-libtiff-2026-10-10`.
Base source: `22800f7af13ede7ee2331a6eaa10014e73cf0bed`.

## Changes and source comparison

| Area | Legacy source | Result |
|---|---|---|
| Main new-window action | MainFormDialog.resx `windowButton.ImageIndex=23` | Original atlas PNG replaces the added vector drawing. |
| Viewer refresh/properties/message/web | MainFormDialog.resx; SubFormDialog.cs image-only toolbar | Packaged resource images, tooltips and accessible captions replace text. |
| Explicit first/last/go/edit and inline return | New explicit navigation/editor entries; SubFormDialog.resx return index 4 | Resource-backed entry points; accessible semantic names retained. First/last/go reuse legacy direction artwork; edit reuses the properties/edit artwork, rather than claiming a dedicated legacy button existed. |
| Column ordering | SettingsColumnsDialog.resx buttonUp/buttonDown.Image | Original literal PNGs replace arrow characters. |
| People/rights paging | New explicit paged lists | Legacy direction resources replace arrow characters. |
| Mail formatting | HtmlEditorControl.Designer.cs image-only bold/italic/underline tools | Original ToolbarBold/Italic/Underline resources replace textual formatting buttons. |
| Mail send / disk save | CreateEmailControl.cs:200–215; CreateDownloadControl.cs:125–139 | Original 16px action images added; original text retained (legacy uses image plus text). |
| Annotation menu | MainFormDialog.cs marker/frame/text/note source indices 27–30 | Corresponding resource icons added without removing menu captions. |
| Editor output commands | DocumentImageEditorControl.cs:974–1128; host save/mail/print commands in SubFormDialog | Added row of eight clipped export/save/mail/print captions removed from parameter toolbar. Same operations exposed in grouped page and thumbnail context menus, with shared guarded commands. |
| Text controls | Source search/selection/settings/confirmation dialogs; DocumentImageEditorControl buttonApplyTo | OK, Cancel, Apply, chooser/search and confirmation captions retained. Explicit recovery/status extensions retain explanatory captions; there is no corresponding legacy icon-only control to substitute. |
| Thumbnail presentation | DocumentImageEditorControl.cs:1115–1133,1173; ImageModel.cs:53–54 | One style: AliceBlue, one-pixel system border, Microsoft Sans Serif 11, 110x110 image box, margin 8, fixed 126x142 tiles, caption at left below the image, recycled pixel scrolling. Same default width and splitter direction in preview/editor. |

`button-construction-inventory.csv` inventories direct Button/ToggleButton
construction sites throughout the tracked WPF sources, including factories;
these counts are not runtime button counts or a claim that every dialog was
opened. Existing toolbar resource mappings were retained. The legacy search also
checked source Image/ImageIndex/SetButtonStyle assignments and non-null RESX
button images, rather than replacing all text indiscriminately.

Resource extraction is reproducible through `tools/Export-LegacyToolbarIcons.ps1`.
The palette/mask atlas is decoded as a bounded literal byte array without object
deserialization; existing toolbar-01 pixels provide an independent decode check.
`toolbar-parity-manifest.json` records each source/resource/index and PNG hash.

## Validation

Final geometry passed 27 actual-WPF checks on each of the 1000-page TIFF
(Managed worker) and 1000-page PDF (Native worker), including 90 resource
command mappings. Both Release GUI builds passed. Focused editor/output/
thumbnail regressions passed 65/65 with zero skips. Final invocations exited
normally, proved completion of their owned process trees, and returned their
unique local mutexes. The tested-source hash manifest and screenshots are
retained in the local evidence root recorded in `validation.json`.

Physical mouse dragging remains BLOCKED: Windows did not grant the proof
window foreground ownership (`OWNED_PHYSICAL_INPUT_UNAVAILABLE`), so the
probe stopped before sending input. That invocation is a failed overall run,
with 26 preceding WPF checks passed; it is not counted as a successful mouse
test. Programmatic WPF width/grid reflow passed in the final runs.
One final Managed invocation also failed in the stand wrapper with a sharing
violation on its private identity file; owned descendants were cleaned up
and the mutex returned. A fresh invocation passed. These attempts are recorded
separately from final successes.

See `validation.json` for final run results and local evidence paths. Focused
checks use actual WPF controls and real immutable image workers. Preview checks
construct the actual shared surface in main-host and independent-viewer modes;
editor checks cover the common surface used by inline and separate editors.
The metadata/access fixture remains simulated; this is not production SQL,
mail delivery or printer acceptance.

The grid matrix uses widths 150/330/570/150/330, checks narrow/wide reflow,
last-page scrolling, hide/restore and resource image accessibility. Editor
checks ensure only legacy parameter/view controls remain in the toolbar,
output operations exist in both menus without invocation during layout, and
selecting/rotating/undoing one page retains other thumbnails. All packaged
command images are decoded and their frozen sources and separate visual
ownership checked. Screenshots are retained in the local evidence roots.

The first presentation-proof attempt selected the variant ListBox instead of
the thumbnail ListBox and failed its style assertion. The probe now obtains
the explicitly owned thumbnail field. Original failure and release receipts
remain at its original evidence path; it was not a product failure.

No deployment is republished by this follow-up. Existing frozen Quality03 and
Corrections02 packages are unchanged. No protected host, legacy source, SQL,
archive fixture, full-page-cache default or other agent checkout is changed.
DIV-168 documents the menu-placement decision and its preserved guards.
