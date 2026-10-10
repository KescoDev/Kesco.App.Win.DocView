# R2 findings and boundaries

H01: the actual native electronic-form chooser uses the classic dialog/action layout and named controls. Four controlled variants exercise unsupported renderer, child completion, renderer failure and cancellation; leases close once. No physical printing was performed.

H02: B-owned save/rendition/annotation/print dialogs close an open popup before closing the dialog and retain focus. Native F4/Escape, second Escape, multiline Enter and keyboard traversal are recorded separately from UIA. The three recorded `editor-main` failures belong to transferred A-owned DocumentEditorWindow and remain an exact handoff; supervisor success does not erase them.

H03: nine actual web close/open-failure variants cover synchronous and delayed cleanup, cleanup errors, owner close, repeated close, cancellation and blocked origin. Browser/endpoint lifetimes are drained outside the Closing callback; subscriptions are removed and completion follows actual closure. No external endpoint was contacted.

UI09-RECOVERY-BUTTON: actual native-shaped unknown-result fixture invokes the mutation once, disables Confirm and exposes Recover. Normal/minimum-size long bodies are captured. The source-owned preview prefixes/actions are localized; A-owned model status text still requires a MessageKey/arguments producer contract. No blind translation of document/user values was introduced.

H05/accessibility: source-owned names participate in live language changes; input/action/splitter names and existing labels were repaired. Row template names follow existing captions, preserving business selection bindings. Meaningful Name without LabeledBy is valid. Generated grid cells and DatePicker inner text parts require container context. A-owned editor/document/message composition remains a handoff. Browser ContentControl containers can have no AutomationPeer; attached metadata alone is not a screen-reader claim. No screen reader was run.

Localization uses explicit source resources for closed choices and formatted static prefixes, preserving original document/user values and typed selections. Model-produced status strings, search criterion captions and archive/server labels require A's source-key contract where not already localized; they are not silently translated as arbitrary data.

Native 96 DPI was measured. 120/144/192 require independent matching monitor/VM and remain BLOCKED_ENV when actual DPI is 96. Raster scaling is not acceptance. Legacy comparison is source-reference cda8bc4eb27e7c72189ed40781b1d10cbebf1537; paired legacy runtime was not run.

Old reports/images are unchanged. Early captures without the installed language context and runs following a failed build are excluded from final acceptance. Capture-only images are not visual PASS; personally reviewed contact sheets and their exact image hashes are listed separately.
