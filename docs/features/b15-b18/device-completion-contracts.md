# Completion device contracts — source evidence and proposed activation decisions

This extends A-COMPLETE-1518; source implementation is not production activation. B owns the single DIV register and shell/startup wiring.

## UDC callback

Legacy TestPrinter v6 config: TIFF FormatID=3, LocationMode=1, 200x200 DPI, output &[TEMP]\Documents / &[DocName(0)].&[ImageType], callback current executable with quoted &[OutFile(0)]. Values verified by metadata-only reflection of original Interop.UDC.dll. MainFormDialog callback parses #document(optional numeric duplicate)#printed-form.tif; first field is DOCUMENT, not image. It originally trusted the output folder and moved bytes before DocImageInsert. Replacement preserves IDs and existing B13 write patterns but retains the source until established save outcome.

Proposed controlled extension before native activation: bind a UDC print to one original captured archive document/image and form, use the existing allowed numeric parenthesis component for a per-intent nonce, retain exact filename/profile/job evidence, inspect held TIFF using the existing worker, and then call B's HeldUdcSaveRequestFactory/UdcReturnWorkflow with the original callback intent. Unknown/foreign/duplicate callbacks cannot create a new save. Filename alone is never authority. No automatic profile rewrite or external driver installation.

## Scanner replacement

Legacy DocControl ScanNewCurrentDoc and SelectScanner are empty. Current stand has the WIA.DeviceManager COM registration but zero Image-class devices. This is observed API availability, not a guessed TWAIN/WIA choice or hardware acceptance.

Proposed replacement: isolated STA WIA Automation owner, bounded device enumeration, explicit selected device/item and supported DPI/source/duplex settings, ordered TIFF transfers into private local owned staging; cancellation kills/drains only the worker; partial pages remain explicit and cannot auto-import. No WIA CommonDialog or WinForms UI in the main process. The Application/Presentation contract remains portable; native activation waits for B's recorded DIV and main-menu integration. No hardware operation is run without an explicitly selected permitted device.

Primary contracts: https://learn.microsoft.com/en-us/previous-versions/windows/desktop/wiaaut/-wiaaut-devicemanager ; https://learn.microsoft.com/en-us/previous-versions/windows/desktop/wiaaut/-wiaaut-iitem-transfer ; https://learn.microsoft.com/en-us/windows-hardware/drivers/image/wia-scanner-tree . WIA Transfer may return a preferred format instead of requested TIFF; output must be inspected and cannot be blindly labelled TIFF.

## PDF24

No PDF24 printer was found. Official Creator 11 manual documents the local DocTool CLI; https://creator.pdf24.org/manual/11/ . A genuine optional adapter may invoke only an explicitly configured installed executable, on a private finished artifact, under bounded process ownership. No network converter, implicit installer, synthetic PDF alias, guessed spooler job ID or uncertain automatic retry. Installation/licensing and native runtime acceptance remain separate until the executable exists.

## Electronic forms

PrintFormSelection alone is not a renderer. The legacy document/form/language/version route and template service must be established; IE POC activation remains prohibited. Unknown renderer stays explicit Unavailable while the exact selection/rights/return contracts are completed.