# B60 menu consumers and typed electronic forms

Exact final A base: `80210635d7ff1605b459ccc08fdf93367cbde4f0` (earlier probe base: `3139fc5f347fca9eb04d6e212d7e81485a1fe4c9`). Existing A files stay outside B product commits. The following files are integration artifacts, not alternative workflows:

1. Copy `MenuConsumerHosts60.cs` to `src/DocView.Presentation.Wpf/MainWindow/MainWindow.MenuConsumers60.cs` (new file). It implements B's optional partial bridge using A's already published HTTP/membership/batch-placement/file-open/file-properties methods.
2. Apply `secondary-menu-consumers.patch` to A-owned DocumentLinksWindow and SimilarDocumentsWindow. Base blobs are in the patch. Links consume captured HTTP strings and existing-window callbacks; Similar consumes the existing CandidateMenuActions60 callbacks. Errors go to the owning window's status.
3. Apply `typed-form-composition.patch` to Program.cs and **also** `typed-form-shutdown.patch` to MainWindow.cs. The first installs SqlTypedElectronicFormMenu60 + TypedElectronicFormService60 + TypedElectronicFormAddress60. The second drains the bounded selection reader before workspace disposal. Do not omit shutdown wiring or replace it with an async Closed handler.

The original three menu host patches were already applied by A. Do not apply them again. B-owned modules and MainWindow.DocumentMenu.cs must be taken from the new B product pin together; the new optional bridge lets B build independently while exact combined validation verifies A capabilities.

4. Apply `end-work-host.patch` to MainWindow.MenuWork60.cs before installing the bridge. This extends the existing captured batch workflow with an `endWork` flag and exposes `EndCapturedWork60Async`; authorization/receipt and owner lifetime remain in the existing workflow. The consumer admits single-row membership, uses Work origin for a batch, and guards both menu and Delete shortcut.
5. For archive metadata recovery on A80210635 use `page-count-display-A80210635.patch`, not the earlier `page-count-display.patch`: the former preserves A60 per-page view rotations. Both versions are retained with explicit bases; do not apply both.

## Behavior

- Archive copy: captured single/multi IDs (comma-separated for Ctrl+C); plain HTTP URL plus CF_HTML with UTF-8 byte offsets and escaped caption/address. Capturing templates performs zero SQL.
- Single-row work membership comes from A's admitted observation; pending/unavailable membership disables work actions rather than assuming membership from list origin. Multi-ID AddToWork invokes A's existing batch-placement workflow, not a loop of single-row changes.
- File Open/Properties invoke A's captured-path host operations. F2/Ctrl+F2/F6/Ctrl+W use the same bindings. External Ctrl+W cannot fall through to archive opening. TextBox/RichTextBox/PasswordBox keep their input. Existing F5 host behavior is retained.
- Selection revisions guard stale menu actions, including leaving and returning to the same row. Host callbacks also receive the guard and own checks after navigation awaits.
- Links offer a submenu of actual existing main-window targets. Similar/loop consumer offers Show only with admitted rights, and Rights independently. The candidate helper is reusable; no missing Loop host is claimed to exist.
- Typed children use legacy СвязиТиповДокументов + ПоляДокументов metadata, answer uses ТипОтвета. AddForm requires НаличиеФормы and absence of electronic data. Reads occur on document selection, coalesced through one bounded queue. Page/focus changes do not read. Before opening, the service rechecks the authorized source/type/URL. Existing-child confirmation is followed by another fresh check.
- Typed routes preserve `currentperson`, `docID`, `fieldID` spelling/order; answer omits fieldID. They never use the unrelated service-contract `contractid` workflow. The owned browser window does not claim a server save receipt. No production URLs are invented or visited by validation.

## Validation

`validation-b60-menu-consumers` is detached at the exact A base above. B menu/Core/ElectronicForms/SQL modules and B-owned DocumentMenu.cs were copied into this disposable checkout; the four integration artifacts above were applied. Final WPF combined build passed with **0 warnings, 0 errors** using Managed TIFF for this UI-only compile. B's own Native WPF/helper build also passed. This does not alter the Native publication profile.

Ten focused tests passed (menu policy, CF_HTML offsets/escaping, typed service authorization/confirmation/URI parameters and admission cancellation/coalescing). The combined metadata/encoding/typed subset separately passed 12 tests.

Actual WPF synthetic-main probe: **30 checks passed in each of Legacy, Light and Dark**. Includes stale-row/return guards, HTML clipboard, linked destination guard, rights-only candidate, typed child/answer composition, disabled AddForm and stale typed action refusing to recheck/launch. Evidence: `artifacts/menu-consumer-handoff/verified-{Legacy,Light,Dark}/menu60.json`. The earlier failed fixture run is retained; it lacked a synthetic AddForm command and was corrected in the probe. No production SQL/browser navigation, native mouse hit-testing or full keyboard acceptance is claimed.

## Remaining acceptance / owner

- **A:** apply these exact consumers, then final actual-row/right-click/native-keyboard combined checks specified by the coordinator. A's final application commit is not yet received.
- **A application pending:** EndWork now has a dedicated captured-ID consumer and exact host patch sharing the existing WorkBatch workflow. Apply the patch and bridge together; actual domain mutation acceptance remains with A.
- **A:** Loop host is absent; outer-scanner/picker host-by-host wiring and header acceptance remain open. Candidate consumer is available, not evidence of a working absent window.
- **B clipboard CLOSED:** Framework reproduction proved the supplied legacy DocViewCopy yields null across processes: Context is not serializable and the only source consumer is commented out. Product/helper 67ff6649 fixes the actual Cyrillic CF_HTML interop issue using numeric entities. Separate Framework readers pass for code/name/multiple IDs/HTML in all three themes (47 checks each). See ../../audits/agent-b-menus-signalr-60-2026-10-14/clipboard-completion.md. No binary deserializer is enabled.
- **Typed form live gate:** SQL projection and actual server editor behavior are source-derived but untested on production. Confirmation currently supplies Yes/No, not the full legacy ConfirmTypeDialog list of existing children. Full parity of that review list remains open.
- Person submenu now requires admitted grouping containing L and all delayed/page actions use the menu revision guard. Exact archive-delete readiness and read-mark origins beyond Work still require admitted host facts. The existing-child review button needs the A-owned universal document picker contract; legacy ConfirmTypeDialog opens SelectDocUniversalDialog, not an embedded list.

SignalR is not re-investigated. No fax work, SQL writes, schema checks, shared cursor policy changes, publication or integration/main changes were performed.
