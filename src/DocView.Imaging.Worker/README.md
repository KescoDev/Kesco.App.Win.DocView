# DocView.Imaging.Worker

PrivateArchiveProbeHost (`--private-archive-probe-v1-stdio`) independently reopens
operation-owned sealed standalone PDF/TIF. Canonical ledger/root/stand-marker/read
leases span one streamed SHA256 and native page traversal. Strict scalar framing,
closed error codes, EOF and actual zero exit; parent owns two-minute deadline and
teardown. No copy, raster, SQL or catalog mutation, and no codec initialization in
the separate filesystem commit command. New B13 runtime acceptance remains pending.

PrivateStandCatalogHost runs before codec/GPU initialization and owns standalone
opaque metadata reads/CAS under a private root marker and exclusive process lock.
Two-MiB catalog, at most32 interrupted temporary files, fsync before same-directory
publication; no blind retry/deletion/native SQL/business validation. This technical
store alone proves no document permission or save receipt. Runtime/crash/ACL and
directory-rename durability acceptance remain pending the complete B13 test phase.
[Assignment](../../docs/features/document-save-private-catalog-assignment.md).

PrivateFiles/PrivateJournalHost is a business-agnostic metadata filesystem command
for the B13 recovery store (`--private-journal-v1-stdio`). It does not initialize
codecs/GPU or reference Domain/DB. Opaque scalar records, per-user/unique-TEMP scope,
marker/ACL, GUID targets, cross-process exclusive lock, conditional hashes and
flush/atomic replace stay in this disposable job. Parent owns10s/finite teardown;
unknown acknowledgements require exact read/CAS, never server-file resend.
Integration/crash/storage acceptance is pending with the complete B13 stage.

PrivateSaveArtifactHost (`--private-save-artifact-v1-stdio`) copies only prepared
native PDF/TIF into its per-user/unique-TEMP private scope, using pooled128KiB,
exclusive output, independent hash and fsync. Durable Copying/FileCreated/Sealed
facts preserve uncertainty; partial state never becomes an automatic copy retry.
Delete requires validated exact ownership and never removes source/foreign files.
One artifact<=1GiB, reserved store<=4GiB/256 operations; record/temp inventory is
bounded. Shared PrivateOwnedFileScope provides marker/ACL/reparse guards for both
private hosts. Parent owns finite process/teardown deadlines. Runtime/crash
acceptance follows complete B13 logic/visual; no SQL or archive completion implied.

PrivateArchiveStageHost (`--private-archive-stage-v1-stdio`) copies only a sealed
private artifact into a marked stand archive Temp. Ownership records stay private
and bind the exact root/archive/token before exclusive creation; Copying/FileCreated/
Sealed distinguish interrupted IO from physical readiness. Existing partial copies
are not retried. Read requires independent bytes/hash; delete requires exact owned
evidence and never traverses the archive. VerifiedArtifactFiles shares bounded
streaming with private retention. No Domain/SQL/codec dependency or save receipt.
Parent owns finite teardown; runtime/crash/UNC acceptance belongs to final B13 tests.

PrivateArchiveCommitHost (`--private-archive-commit-v1-stdio`) publishes an immutable
operation-named file in the marked stand Saved directory. It requires an exact sealed
stage under the shared artifact lock and records Copying/FileCreated/Sealed before
acknowledging independently verified content. Existing incomplete attempts are never
resumed. Canonical files/records survive stage cleanup; explicit exact removal is a
separate simulator catalog responsibility. Same1GiB/4GiB/256 bounds, pooled128KiB,
fsync, marker/reparse guards; private scalar framing only, no SQL/business identities.
Runtime/crash/UNC acceptance follows complete B13 logic and visual implementation.

Display hosts compose the optional Skia GPU renderer, lazily probing hardware;
`DOCVIEW_RENDER_BACKEND=cpu` disables driver initialization for diagnostics and
parent recovery. This internal environment override introduces no UI setting.
GPU failure/unavailability returns the same bounded CPU display contract. A
closed `PageReply.Acceleration` outcome reaches the parent's structured logger.
No driver identifiers or document text appear in diagnostics. The parent retries
a failed read-only preview transport once in a CPU-only worker (DIV-120), never
native output/mutations or caller cancellation. Graphics resources live only on
the synchronous worker thread. Hardware performance remains unverified on the
current CPU-only test stand.

Source preparation/selected-page preview also compose `SkiaRasterPageDecoder` for
local JPEG/PNG/BMP. The sealed working copy retains the original encoding. The
native-output host separately admits full Gray/RGB JPEG with known DPI into PDF,
with exact encoded-byte verification and explicit profile/crop/budget gates.
Other raster conversions remain pending. Single raster admission
is 32 million source pixels, with the existing process job/deadline and bounded
viewport reply. This limit does not change TIFF/PDF rendering. Density/header
inspection allocates bounded metadata only; PNG/BMP preview may decode the full
admitted raster inside the worker. New raster acceptance follows B12 logic/visual.

Private win-x64 .NET 10 console host of Imaging. Preview launches with `--stdio` by
ProcessPageRenderer. It has no WPF, database or integration dependencies. Reads
one little-endian Int32 JSON-length/request, then writes length/reply/BGRA. Stdout
is protocol-only; codec error text is not exposed. EOF closes PDFium. The parent
owns deadlines, Windows job limits and termination; the next request can restart
after a crash/cancellation. This is process isolation, not a security sandbox.

WPF build/publish copies this complete framework-dependent output and licenses
into `ImagingWorker/`. It requires the x64 .NET 10 runtime. Native PDFium assets
stay in this deployment unit. Real-process tests verify render/error recovery,
cancellation and timeout. Do not launch it as a user-facing application.

B12 also provides one-shot `--prepare-stdio` (private copy/hash/native page headers,
metadata batches/Ready) and `--delete-private-stdio` (single owned GUID artifact).
ProcessEditingArtifactProvider owns their jobs, finite deadlines and confirmed
zero exits. Copy/inspection never rewrites the source and never rasterizes all
pages. Cleanup runs in a separate process so a filesystem stall is externally
terminable; it never recursively deletes a directory. New B12 tests/GUI and actual
editor UI/write capabilities remain pending after full logic/visual.

`--stdio` additionally accepts metadata-only cache probes with zero pixel bytes.
B12 `--render-once-stdio` renders one bounded page from a borrowed private artifact
using source-coordinate crop/flips/rotation; success requires the actual zero exit.
The parent observes its deadline, worker exit and lease readers before deleting
any private file. This does not implement document serialization or B13 saving.

B12 `--annotations-once-stdio` reads only the selected page's bounded annotation
metadata. It never opens embedded filenames/links, changes the sealed source or
logs annotation contents. PDF handles and TIFF buffers belong to that request;
the complete validated projection precedes Start/Mark/Ready publication. The
parent shares preview admission (one active, eight waits), a 30-second deadline
and a 512 MiB job, and rejects incomplete messages or a nonzero process exit.
Inspection alone does not enable annotation rendering/writing; new stage tests
and GUI follow completion of the whole B12 logic and visual assignment.

B12 `--prepare-output-stdio` receives bounded Begin/ordered Source/ordered Pages/
ordered Annotation/Finish/EOF, then chooses its separate PDF/TIFF writer. Input v3
adds supported Wang authoring metadata, captured explicit codepage and first-save
time; v1/v2 are rejected. Page/source frames remain 128 KiB; each annotation is
bounded to 512 KiB, 4096/page, 65536 total and eight million decoded characters.
The writer closes/reopens its private output before native metadata/Ready; the
parent requires EOF and actual zero exit. No archive/DB writes or arbitrary path
cleanup. The enclosing provider owns source readers and registers every target
before dispatch, including failed partials. PDF content/resource/layer-preserving
native preparation and TIFF raw copy/bounded sample-preserving physical edits
build; TIFF has a 32767-page limit. TIFF Gray/BW use the shared native unsigned
sampler, with sample-layout revalidation after output reopen. Colour preview uses
`--render-color-v2-stdio` so an older worker refuses the unsupported mode.
Unsupported Wang geometry, alpha/ICC/PDF/mixed-raster conversion,
DB stamps, actual fidelity/performance stage coverage and GUI remain pending.
Wang patches/new markers/frame/text/note/explicit ordinal removals are connected
for known original-orientation geometry. Explicit TIFF Burn composes admitted RGB8
tiles through Skia/HarfBuzz, independent of viewer filters; precision loss is refused
and tag removal/layout are verified on reopen (DIV-096). The writer validates before output creation, retains
unrelated records and rechecks written tag hashes after closing/reopening output.
PDF Burn now admits static original AP through native flatten with bounded
before/after rendition validation and native reload, before spatial edits.

PDF preview/output now compose `SkiaPdfAnnotationAppearance` through
`IPdfAnnotationAppearance`: bounded vector notes, strict editable font embedding,
versioned metadata, native Form AP and closed-output metadata verification.
Unknown original annotations retain native rendering; own note authoring preserves
captured text direction after native page rotation. New note fidelity/font/GUI acceptance
remains pending; see [assignment](../../docs/features/pdf-note-authoring-assignment.md).

Pure raster TIFF output is separately admitted by `RasterTiffDocumentOutputWriter`
for canonical BMP24, admitted baseline/progressive Gray/RGB JPEG and static opaque
PNG8 Gray/RGB. The same framed plan, registered parent-owned target,
job/deadline and complete Ready/exit contract apply. It creates no intermediate
files, writes bounded lossless tiles and verifies decoded sample digests on reopen.
New BMP notes reuse Wang Keep with exact tag evidence or the injected portable
compositor for explicit tiled Burn; unsupported encoding/geometry fails in admission.
Canonical BMP Gray/BW uses the same raw-sample conversion for preview and output;
unburned output is Gray8/BW1 and Burn retains layer colours in RGB8. Its mono preview
holds two crop rows and bounded viewport buffers under the existing job/deadline.
JPEG native decode uses one writer-owned lazy ≤128 MB BGRA scratch, shared across
selected pages, without preview resampling or profile conversion. One page's borrow
ends in finally; the scratch is cleared at teardown. Sealed source hash/native
facts/color admission precede output; EXIF1–8 is normalized once in source windows.
JPEG Gray/BW uses the same native-size sample decoder and normalized row source
before viewport interpolation. Gray8/BW1 output remains separate from colored
Burn layers. Preview scratch lasts one request and never enters a page cache.
PNG native/mono uses streaming CRC/container/profile admission before codec
construction: ≤64 MiB/source, ≤256 MiB included encoded bytes, shared native scratch
≤128 MB, metadata≤1 MiB. Unsupported alpha/palette/16-bit/EXIF/HDR/animation/profile
features are refused; mono and colored Keep/Burn layers share the existing pipeline.
Mixed classic TIFF/BMP/JPEG/PNG pages use the raw TIFF writer, which writes generated raster
tiles directly while preserving surrounding native TIFF pages. Same source admission,
layer policy and reopen evidence apply; heterogeneous TIFF endian and broader
profile/format conversions fail before output publication.
No whole-page raster replaces PDF content. Unsupported flags/appearance cases
still fail; native corpus/GUI/performance acceptance remains pending (DIV-097).

--stamp-bitmap-v1-stdio accepts a versioned <=4 KiB header, at most 8 MiB raw encoded
bytes and exact stdin EOF before processing. It returns actual DPI and bounded
straight-alpha pixels, or a fixed safe failure code/nonzero exit. No paths, DB,
signature mutation or content diagnostics. Engine admits BMP BI_RGB and bounded PNG;
dedicated protocol/pixel/fault tests remain in the final B12 acceptance phase.

--stamp-compose-v1-stdio receives one opaque base frame and a declared sequential
set of bounded encoded stamp layers. It decodes/draws each layer before advancing,
checks total input budget and EOF, then emits one complete result. No collection
of all decoded stamps, bitmap rotation copies, DB reads or private content logs.
The parent verifies actual exit and excludes base-file-only cache evidence.

--annotation-groups-once-stdio accepts one bounded metadata request and emits a
complete distinct author catalog as Start/Group/Ready frames. No page raster, note
body or DIB is decoded; error codes contain no source content. The parent owns the
finite process/job lifetime and validates EOF plus actual exit. New tests follow
the remaining B12 visual work.
