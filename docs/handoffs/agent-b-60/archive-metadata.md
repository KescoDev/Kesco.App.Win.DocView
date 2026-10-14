# Archive metadata compatibility, B60

User revision: no dialog, no metadata synchronization and no SQL writes. Render an archive image using the physical file's page count and byte length; report the discrepancy through the mail connector stub. Private editing/import integrity checks remain strict.

Current premerge correction: see [R60-B04](mail-storage-failure.md), product pin `4aa24ad1`. Storage failure must not prevent display; retry is demand-driven after one minute. For A80210635 use `page-count-display-A80210635.patch`; the older base and evidence below are historical.

## A-owned display handoff

Base: `52ef08faeb5e6a42c641a92a8834e6f955812e30`. Apply `page-count-display.patch` to the six A-owned files listed in that patch. The patch records their base blob IDs. Copy `ArchiveMetadataDisplay60Tests.cs` into `tests/DocView.Tests` for the regression check. B has not edited those product files in its branch.

This handoff is required for correct navigation and thumbnail bounds when physical pages differ from SQL metadata. It changes only the display session's observed page count; the original metadata record remains unchanged. There are no new SQL reads on page/thumbnail selection, dialogs, settings windows or write procedures.

Validation checkout: `C:/docView_migration/validation-b60-metadata`, detached at the base above, with B's metadata renderer/outbox/Wang changes and this exact handoff. Filter: `ArchivePageCountMismatch60Tests|ArchiveMetadataDisplay60Tests|DocumentViewerContentTests`. The display regressions cover both 7→1 and 1→2 pages, thumbnails, navigation, unchanged metadata and no additional authorization reads after admission. All 30 targeted tests passed in the final combined run. This is not a live SQL or GUI acceptance result.

## Mail stub

Pending items: `%LOCALAPPDATA%/DocView/PendingErrorMail/ArchiveMetadataMismatch`. Atomic JSON files contain the original legacy XSLT HTML body, subject, scalar mismatch diagnostics and `Status=PendingConnector`; no document attachment. No SMTP delivery has been enabled.

Legacy settings come from `HKCU/Software/Kesco`: `SmtpServer` and `Email_support`. The latter is both sender and recipient; display name is DocView, HTML uses UTF-8. Reads never create or update registry values. Source: old `AppEnvironment.cs:1073`, `Kesco.Lib.Win.Options/Root.cs`, `OptionCollection.FolderKey`, and `Kesco.Lib.Win.Log/LogModule.SendMail`.

Repeat suppression follows `LogModule.WriteEx` and `SentMessage.Equals`: invariant case-insensitive host/user/function/subject key, 20 minutes from the first admitted report, expiration at the boundary, no extension on duplicates. Legacy mistakenly fills user from Computer; this behavior is retained. Image ID/counts/bytes are body data and do not split the subject. Cache is in memory for the renderer/outbox lifetime, as in the legacy log-module lifetime. Restart permits a new report. A failed durable write is not cached, allowing retry. The general-purpose logging queue is unchanged; this rule covers archive metadata notifications introduced here.

## Corpus findings

36 files, 38 physical pages. Original log showed PageCountMismatch on 26 distinct image IDs. With physical metadata fallback, 35 files opened before the separate Wang fix. With the Wang fix and explicit source codepage 1251, all 36 files / 38 pages and all thumbnails render through the actual ProcessPageRenderer. The series produced one pending mail item under the 20-minute policy. No live SQL was used; archive copies and expected counts extracted from the supplied log were used.

11562.TIF has one page and two Wang marks (Text and Marker). Its SHA256 is `93EA617EC78465F0B191923921D01F6BF4334263BFC0EFB08CBE98555EBCF7E2`. With no encoding profile, text decoding refuses unknown encoding. With explicit 1251, the old reader additionally rejected OiAnoDat for mark kind 6. Legacy ignores that payload for Marker. The fix keeps its original record bytes and does not apply rotation to its geometry. Actual import/render now succeeds: two editable marks, no opaque records, all-versus-hidden rendering differs by 149619 pixels; the source hash is unchanged.

Latest user revision supersedes the initial 1251-only profile: default `DocumentAnnotations.SourceCodePage=65001` tries strict UTF-8 first. Only a text-decoding failure retries the entire Wang tag as Windows-1251. Structural errors never become successful decoding merely by changing encoding. Explicit 1251 is retained; explicit null/invalid configuration remains unknown. The resolved `WangAnnotationValues.SourceCodePage` is used for subsequent targeted rewrites; group filtering uses the same whole-tag decision. No existing publication ZIP was changed.

Eight independent synthetic reader/writer checks pass, including UTF-8, 1251 fallback, explicit/unknown profiles, malformed envelopes, untouched-byte preservation and edits retaining the resolved encoding. `native-11562-utf8-fallback/corpus.json` confirms two annotations, no opaque content, unchanged source, and pixels identical to the explicit-1251 run. The `--wang` probe reports SourceCodePage=1251 and UsedEncodingFallback=true. This establishes the implemented fallback, not universal encoding detection.

Local evidence (not committed because documents/logs contain private data): `C:/docView_migration/artifacts/AgentB-Corpus60/native-11562-marker-fixed`, `archive-production-counts-marker-fixed`, `mail20-tests.txt`, and `combined-tests-current.txt`. Earlier failed combined builds are retained separately; only the final successful run is acceptance evidence.

## Legacy page-count writes

Legacy writes metadata through `sp_ИзображенияДокументов_InsUpd`. `Kesco.Lib.Win.Data/DALC/Documents/DocImageDALC.cs:446` passes `@Страниц` in DocImageInsert; the update path passes it at line 505. `DocControlImageEditor.cs:500–525` saves/moves the file before insertion with `im.PagesChosenCount`. `AddDBDocDialog.cs:1097–1108` reads `ImageModel.Count` and calls DocImageFileUpdate. These source paths identify when legacy writes the count; they do not establish which historical operation caused this corpus's discrepancies. The new compatibility path never invokes these write routes.
