# DocView.Imaging.Worker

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
