# B14.01 acceptance matrix for the integration test phase

This table was a specification, **not an executed test report at B14.01**. Tests/tools
and GUI/native workflows were outside that original slice. The B14.03 task subsequently
authorized new output tests and a local filesystem adapter; executed coverage is
recorded below. Historical B14.01 handoff/baseline remains unchanged.
Exact source paths/methods/lines are in [legacy analysis](legacy-analysis.md).

Notation: S = immutable selection; F = completed current facts for selected slots;
G = existing DocumentEditingSnapshot; version = client-owned ContentVersion, not
SQL rowversion. Unless varied, identity/revision/source/support/right match, a
Download reason has two nonpadding characters, and graph/artifact metadata is valid.
Future unit inputs must be synthetic values rather than real document content.

| Scenario / evidence | Input | Expected plan or refusal | Future test layer | Native/external needed |
| --- | --- | --- | --- | --- |
| Single archive image; MainFormDialog.SendDocumentsOut / ItemToSend ctor | S has real DocID/ImageID, two included pages; F matches | Valid Download, one item, two current-order pages; no audit/IO | Domain, Application; GUI wiring later | None for plan; SQL/codec for release |
| Multiple documents; AttachmentsCollectionControl.GetSortedImagesToSend | Captured attachment order D2, D1, D3; current facts in another order | Preserve D2,D1,D3 exactly; no ID/name sorting | Domain; GUI sort capture | None for plan |
| Default sort vs manual drag; InsertLabel / MoveLabel | UI creates each appropriate order snapshot | Each plan follows its own capture; later name/size/drag changes cannot reorder an old plan | Domain, GUI | GUI for culture/label sorting |
| Several images of same document; DocumentModelToSend.ValidImages | Same DocID, different ImageIDs and original indices | All chosen images retained in attachment order; main has no suffix, nonmain index 2 has `_2` | Domain, GUI | None for plan |
| Chosen subset/current page movement; ImageModel.GetSortedPages | G order C,A,B; selected IDs B,C | Output C,B; original ArtifactId/SourcePageIndex unchanged | Domain; editing integration | None |
| All included vs focus; HaveToSend / PagesChosen | G has A included, B excluded; All, empty selected-ID array | A only; focus does not infer a page choice | Domain, GUI | None for plan |
| Duplicate page selection; task guard over source membership | Selected IDs A,A | InvalidSelection / DuplicateIdentity; no plan | Domain | None |
| Unknown/default/excluded selected page; existing editor included-only contract | Selected unknown/empty GUID or excluded B | InvalidSelection / InvalidPage | Domain | None |
| Empty paged content; Download.CheckForEmptyAttachments / task | Selected paged item, no included rows; or Selected empty IDs | InvalidSelection / EmptyOutput; never Valid empty | Domain, GUI | None |
| No selected items; HaveToSend / task | Nonempty valid draft, every IsSelected=false; F empty | InvalidSelection / EmptyOutput | Domain | None |
| Empty/default draft; task / aggregation identities | Empty or default Items | EmptyOutput or InvalidShape respectively; empty Min All does not authorize output | Domain | None |
| Single print fragment; DocPrintDialog.UISetup / ImageModel.BuildUnsafeCopy | Fragment page A with positive native rectangle inside current crop | Fragment validates, Print rights evaluated, then UnsupportedCapability (PrintContractRequired when support otherwise matches) | Domain; future B16 Application/GUI | None for shape; printer/adapter later |
| Invalid fragment | Missing fragment/page; nonfinite/zero/off-page rectangle; outside retained crop; extra Selected IDs | InvalidSelection / InvalidFragment | Domain | None |
| Direct Email/Download fragment; send-dialog disabled crop settings | Otherwise valid explicit Fragment | UnsupportedCapability / DirectFragmentUnsupported, no plan; candidate needs integrator decision | Domain, GUI after decision | No native required to refuse |
| Existing crop independent of direct fragment; B12 EditingPage | All/Selected G already has valid persisted crop | Preserve crop exactly in Download/Email plan | Domain; future imaging | Codec for fidelity only |
| Format selection; ImageModel.GetExtension / B12 | Paged G Format Pdf or Tiff | Retain format; extension `Pdf` or `Tiff`, no encoding | Domain | None; codec to prepare |
| Colour intent; ApplyChanges / accepted DIV-116 | Pages Color/Grayscale/BlackWhite/Preserve | Exact per-page choices survive; no inspection-derived colour rewriting | Domain; future imaging | Codec to confirm fidelity |
| Annotations/stamps; writer Keep/Burn/Lose / existing EditingPage enums | Mixed valid Keep/Burn/Remove annotation and Burn/Remove stamp policies; hydrated marks | Retain exact policies/selected-page hydrated marks; unhydrated source layers remain leased | Domain; imaging integration | Native layer inspection/writer for actual output |
| Invalid hydrated layer metadata; existing editing validation | Wrong page key, default marks, duplicate mark IDs/ordinals, invalid bounds/style/text | Typed invalid/capacity refusal before plan; no raw content diagnostic | Domain | None |
| Local original file; CreateDownloadControl.TryToDownloadFile / GetImageModelBytes | Local registration, OriginalFile, no graph/pages/fragment, original extension `docx` | Valid Download/Email if F permits/supports; zero pages is valid **file** output; no synthetic archive ID or encoding intent | Domain, Application, later file integration | None for plan; registered lease needed to copy |
| Contradictory OriginalFile | Archive source, editing graph, nonzero editing revision, selected pages, fragment or artifact declarations | InvalidSelection / InvalidShape | Domain | None |
| Archive/local mixed Email selection; AddFilesFromComputer / AddDoc | Archive image plus registered local file after explicit admission | Valid exact mixed order if both current Email rights/support permit | Domain, GUI | SQL/local registration/codec at integration |
| Local provenance / unsaved rights; ResetFilesSendRights | Free/Scan/Fax/ImageFolder local source; supplied F | Evaluate supplied current rights; never infer All solely from local registration or presence of file | Domain, Application; source-provider SQL | Actual provenance reader/registry for release |
| Linked docs; SearchLinkedDocuments / SelectDocumentsEventArgs | Explicit selected linked item with independent rights | Same validation as direct archive image; no expansion or inherited right | Domain, GUI, SQL contract | SQL/UI to produce facts, not for plan |
| Download right separate from Email/Print; SendRight enum | F Download=true, Email=false, Print=false | Download valid; Email RightsDenied; Print RightsDenied | Domain | None |
| Mixed chosen-operation rights; AddDoc rejected-notification / toolbar Min | Selected A allowed, B denied for chosen operation | ReviewRequired / MixedRights; **no** success with only A. New explicit S containing A may succeed | Domain, Application, GUI | SQL for real revoked rights |
| Unrelated mixed rights | All selected Download allowed, Email/Print vary | Download valid; unrelated variation does not broaden/deny Download | Domain | None |
| Revoked chosen right | Captured right allowed; current right denied on all selected slots | RightsDenied / TransportDenied; old capture grants nothing | Domain, Application, SQL integration | SQL for release-time check |
| Stale/unavailable source; current B14 freshness requirement | Missing availability, changed source/version/editing revision in F | ReviewRequired / SourceChanged; no retargeting or graph recapture | Domain, Application | Provider/registry to produce actual facts |
| Inconsistent graph revision | Captured facts editing revision differs from G.Revision | InvalidSelection / InvalidShape before authorization | Domain | None |
| Unsupported exact transport options | Chosen current right allowed, SupportedTransports denies | UnsupportedCapability / TransportUnsupported; no render attempt | Domain, Application; adapter contract | Native adapter needed to establish actual support |
| Print contract gate; print group-filter/copied-layout route | All Print rights and supplied support true | UnsupportedCapability / PrintContractRequired; generic PDF/TIFF options cannot stand in for full print request | Domain; future B16 | Full print adapter later |
| Raw custom name and extension; BuildFileToSendName | Raw name ` invoice.pdf `, auto off, Pdf | Exact basename with padding/dot retained, then `.Pdf`; no trim or extension removal | Domain, platform integration | OS final validation later |
| Auto fallback/index | Custom null/empty OR auto on; supplied platform basename `document`; main/index variants | `document`, or `document_2` for nonmain index 2; current attachment position never replaces index | Domain, GUI | Platform projection for unsafe raw display name |
| Logical path name guard | Custom `../file`, slash/backslash, colon, empty automatic, `.`/`..` | ReviewRequired / UnsafeLogicalName; raw value unchanged; NUL is malformed input | Domain, GUI | None for logical guard; OS validation still separate |
| Same-name collisions; Disk `_copy_N` vs Email attachment concatenation | Two distinct sources derive same logical name | Both remain in plan; no fabricated OS collision winner/suffix. Disk adapter probes destination; Email follows its own naming behavior | Domain, filesystem/Email integration | Destination/transport to decide collision |
| Repeated stable item/source identity | Duplicate ItemId, ImageId even with changed DocID, RegistrationId even with changed provenance | InvalidSelection / DuplicateIdentity | Domain | None |
| Current facts composition | Default/empty/missing/extra F, foreign ItemId; duplicates; malformed source | ReviewRequired / FactsUnavailable for composition mismatch; duplicates InvalidSelection / DuplicateIdentity; malformed rows InvalidShape | Domain, Application | None for synthetic review |
| Source page bounds | SourcePageIndex >= inspected PageCount, negative index, missing/duplicate artifact | InvalidPage or DuplicateIdentity; no guessed codec/page count | Domain; native inspection contract | Inspector for real counts |
| Invalid enum/default/null shape | Cast unknown transport/content/page-choice/format/colour/policy/provenance; default GUID/arrays/null rows | InvalidSelection with safe shape/page diagnostic; never falls through to All/permission | Domain | None |
| Oversized selection/metadata | 10,001 items; >100,000 aggregate graph pages/inspection entries/IDs/marks; >64K string; >8Mi characters | InvalidSelection / CapacityExceeded; no truncation/bitmap buffering | Domain; performance metadata benchmark | None |
| Raw Download reason; CheckForEmptyReason | Padding-only/one trimmed char vs `  ab  ` | ReasonRequired for former; latter retained verbatim in valid plan | Domain, GUI | None; later audit projection preserves server contract |
| Facts read unavailable/timed out | Application Unavailable()/TimedOut() on valid S | ReviewRequired / FactsUnavailable; caller still has typed read status; no old facts fallback/retry | Application | Fake completed outcome for unit test; real provider later |
| Cancellation before/after pure review | Already cancelled token; cancellation before final return | OperationCanceledException; no output effect or plan publication by Review | Application | None |
| Deterministic detached snapshot | Same S/F twice; create new S/G/Name after first plan | Same metadata order/options/facts outcome; first plan stays unchanged | Domain, Application | None |
| Duplicate UI submit; StartDownload / StartSend / Send guards | Submit twice during future owner release | Planner remains reentrant/pure; future owner serializes release and issues receipts once | Application owner, GUI integration | Transport simulator later |
| Settings/audit absent in planning; UseParametersToSave / DALC / log calls | Build/review any valid/refused selection | No settings writes, SQL/DB audit, mail/printer/file calls; future adapters must preserve pre-release legacy audit gates | Architecture, SQL integration, end-to-end | SQL/transport stand only in later integration |
| Email body-only confirmation; CheckForEmptyAttachments | Empty document S but future mail body populated | No OutputPlan; separate B15 body-only flow handles explicit confirmation | Domain, future B15 GUI | Mail simulator later |

Scope gates apply to positive expectations: a valid plan does not prove native
fidelity, OS filename usability, fresh SQL authorization, delivery, audit parity
or production behavior. See [decision candidates](decision-candidates.md).

## Executed B14.03 coverage — 06.10.2026

New quick suite: 132 executed/PASS, 0 FAIL/SKIP, covering plan, workflow and local
adapter together; this is not 132 planner-only tests. Exact commands, real/injected
classification and integration gates:
[filesystem validation](../document-output-filesystem/validation.md).
All method names below belong to
[OutputPlanTests.cs](../../../tests/DocView.Tests/DocumentOutput/OutputPlanTests.cs)
and use the real public builder with synthetic fixtures.

| Closed scenario groups from this specification | Actual test methods | Result / limit |
| --- | --- | --- |
| Empty/default/unchecked, duplicate identities, malformed/default enums/IDs, contradictory OriginalFile | `InvalidCompositionNeverProducesAPlan`, `PageCapacityAndOriginalFileContradictionsAreNotSilentlyTruncatedOrConverted` | PASS; bounded metadata, no native bytes |
| Independent transport rights, mixed chosen rights without partial plan, explicit subset, Print contract gate | `TransportRightsAreIndependentAndPrintStillHasItsContractGate`, `MixedRightsRefuseTheWholeCaptureUntilAnExplicitSubsetIsChosen` | PASS on synthetic current facts; actual SQL source remains integration gate |
| Stale/unavailable/source/version/revision facts; missing/extra/mismatched facts | `FreshFactsCannotRetargetAnImmutableCapture`, `MissingExtraAndMismatchedFactsNeverAuthorizeOutput` | PASS; no retarget/fallback |
| Current selected order/original source indices, immutable captured options/crop/colour, excluded/unknown/out-of-range pages | `SelectedMembershipProjectsCurrentOrderAndRetainsCapturedOptions`, `InvalidPagesHaveTypedRefusals` | PASS metadata; real encoded pages/stamps/annotations remain gate |
| Download fragment refusal and Print fragment contract gate | `DirectDownloadFragmentRemainsGatedAndPrintFragmentStillNeedsB16` | PASS; no Print/fragment rendering implementation |
| Raw/custom/automatic names, nonmain index, raw reason, captured order, string/item/page capacities | `NamesReasonsOrderAndMetadataBoundsArePreservedWithoutFilesystemPolicy`, `PageCapacityAndOriginalFileContradictionsAreNotSilentlyTruncatedOrConverted` | PASS; Windows naming separately tested in adapter |
| Strict disk outcome status/issue combinations | `MisleadingOutcomeCombinationsAreRejected` | PASS, new B14.03 hardening |

Local OriginalFile plans also drive real copy/reopen/hash in LocalDiskOutputTests.
Archive admission, final guard, cancellation/owner/busy and stale facts at release
are tested in DiskOutputWorkflowTests; see the disk matrix and validation above.
UI sorting/drag/focus/settings/body-only mail, real linked/provenance SQL rights,
native layer/format fidelity and delivery/audit parity are not closed by these tests.
