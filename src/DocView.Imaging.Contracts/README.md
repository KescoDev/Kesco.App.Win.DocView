# DocView.Imaging.Contracts

PrivateStandCatalogProtocol is the bounded opaque B13 simulator metadata exchange:
two-MiB payload/four-MiB private base64 frame, exact request identity and full-record
digest CAS. It carries no native save authority. Roots are private per-user/owned
TEMP scopes; default formatting excludes payload/root/digest.
[Assignment](../../docs/features/document-save-private-catalog-assignment.md).

B13 PrivateSaveArtifactProtocol carries only scalar operation/artifact evidence
and private copy/read/delete requests. Default per-user or unique-TEMP roots,
native TIF/PDF,1GiB artifact/4GiB store/256 operations and bounded JSON are enforced
on both IPC ends. Source workspace resolution stays in trusted Infrastructure;
no Domain, SQL, UI, handles or replayable save request enter this assembly.
Physical copy durability is separate from native/archive save and authority.
[Assignment](../../docs/features/document-save-artifact-storage.md).

PrivateArchiveStageProtocol adds only a filesystem stand boundary with fixed
archive labels, marked local/UNC or unique TEMP scopes and GUID Temp basenames.
Opaque roots remain private stdin data. It carries no business save request, SQL
signature/receipt or authority to clear a native draft. Ledger ownership and actual
physical IO remain worker responsibilities, with finite parent transport lifetime.

PrivateArchiveCommitProtocol binds immutable stand Saved content to its exact stage,
operation and native artifact descriptor. Copy/read/delete use the existing root
allowlist and8KiB scalar bound; acknowledgement proves only physical content.
Database IDs/properties, arbitrary basenames and native save authority are absent.

`NativeSourceFormat` describes private working encodings (including local JPG/PNG/BMP),
not archive storage eligibility. `NativeRasterPage` retains raw orientation and
independent optional DPI; normalized geometry is validated on both IPC ends.
`IRasterPageDecoder` separates worker-only stream-backed inspection/preview from
native output. Cleanup derives a canonical extension only from admitted formats.
See [raster assignment](../../docs/features/document-raster-import-assignment.md).

PageRequest has an optional normalized native region and a probe-only mode;
PageReply/PageFrame may carry physical handle stamps plus an opaque copy identity.
Missing evidence always means a cache miss. These additions carry no permission,
path or pixel payload in a probe reply. Cached pixel buffers remain immutable.

Database/UI-neutral bounded page DTOs and IPC allocation limits. Application,
Infrastructure and the isolated decoder share these contracts; this assembly
references only .NET. PageFrame transfers ownership of opaque BGRA bytes to its
caller. Maximum output: four million pixels, 4096 per edge; JSON header: 8192 bytes.
PageRequest is the worker's technical request, not Domain's archive-list page.
Validation and sizing are covered by ImagingTests and real-worker contract tests.

B12 SourcePreparationProtocol is separate from display PageRequest: bounded
metadata batches plus a final immutable-copy SHA-256 receipt, no document/raster
payload. NativeEditingPage retains original TIFF orientation/resolution/unit and
PDF boxes/rotation separately from normalized editing extents. Paths stay private
to the adapters. Native PDF facts retain direct MediaBox/CropBox absence separately
from effective inherited/default bounds; normalization must not invent page entries.
PrivateArtifactCleanupProtocol derives one GUID-named
target inside the owned per-instance workspace; no arbitrary/recursive deletion.
These B12 contracts build; new stage coverage follows all editor logic and visual.

B12 `AnnotationInspectionProtocol` is a separate one-shot selected-page metadata
contract: Start/ordered Mark/Ready, at most 4096 marks and 8 Mi decoded characters,
with each JSON message bounded to 512 KiB. It carries portable bounds/style/text
and original ordinal identities, never DIB/native handles or authorization. A
nullable TIFF source codepage means unknown, not an inferred process default.
The owning adapter requires EOF and an actual zero worker exit before accepting
metadata; unsupported layers stay explicitly opaque in the private artifact.

StampGeometry is pure shared coordinate math for the worker compositor and portable
pointer placement. It reconstructs the legacy PDF pixel grid, physical stamp size,
quarter-turn corner correction and source-to-frame mapping without loading native
code. Placement proposals carry source units and never constitute write permission.

B12 NativeOutputPlan is immutable worker-only PDF/TIFF included-page/source metadata, without
native/UI/Domain dependencies; it is not itself a single IPC frame or a save request.
It separates explicit output/removal policy from view visibility and unknown appearance
support. PreparedNativeOutput carries closed-stream physical evidence only, never DB IDs
or permission. NativeOutputProtocol frames Begin/Source/Pages/Annotation/Finish with
validated format/positions/counts and bounded JSON. Input v3 adds supported Wang
authoring metadata after v2's explicit NativePixelColor; v1/v2 input is rejected
instead of silently preparing original colours or dropping changes. Pages remain
128 KiB; each separate edit <=512 KiB, with count/decoded-character budgets. Metadata
replies retain shared v1. PageRequest also carries explicit colour for the new
colour-preview mode; ordinary B10 cache requests still use original colours.
Enclosing provider owns sealed sources,
job and partial cleanup; the Application queue rechecks authority and retains dirty.
TIFF Gray/BW, original-colour intent and bounded native Wang edits are connected;
explicit codepage/time remains private and no view filter enters output. Alpha/ICC/
PDF conversion, stamp/full AP/mixed-format capabilities and new stage coverage remain pending;
coverage follows all B12 logic/visual.

`IPdfAnnotationAppearance` is the worker-local vector appearance port: one owned
<=16 MiB single-page PDF in local point units, no source-page rewrite, native
handles, UI or authority. Imaging imports it into a PDF annotation and enforces
the 64 MiB request budget; Rasterization implements the shared text layout and
font-embedding admission. Existing NativeAnnotationEdit IPC carries its bounded
input without transporting encoded AP bytes through the desktop process.

StampBitmapProtocol defines one-shot private raw-binary input (8 MiB) and bounded
straight-alpha BGRA output (shared four-million-pixel limit) with physical DPI.
The <=4 KiB JSON header carries only version/size/explicit transparency mode;
ordinary bottom-left and DSP white color keys remain distinct. No DB authority,
base64, filenames or signature receipt are part of this technical protocol.
PdfRasterGeometry/PdfRasterWindow describe the explicit legacy PDF source grid and
covering crop in pure metadata. Application's EditingOutputGeometryPolicy and
worker PdfBaseRaster share these dimensions before decoding; rendering allocation
caps remain worker-owned. No output-derived dimensions, native handle, UI or full
page cache enter this contract. See the
[PDF-to-TIFF assignment](../../docs/features/document-pdf-tiff-assignment.md).

AnnotationGroupProtocol bounds one explicit full-document author scan to100000
ordered native indices,4096 distinct labels and8MiB decoded characters. Separate
validation-only indices prevent hydrated draft removals from reviving source labels.
Group labels are private metadata, never authority/logging state; strict frames and
terminal process verification remain the technical adapter's responsibility.
