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

B12 `--annotations-once-stdio` reads only the selected page's bounded annotation
metadata. It never opens embedded filenames/links, changes the sealed source or
logs annotation contents. PDF handles and TIFF buffers belong to that request;
the complete validated projection precedes Start/Mark/Ready publication. The
parent shares preview admission (one active, eight waits), a 30-second deadline
and a 512 MiB job, and rejects incomplete messages or a nonzero process exit.
Inspection alone does not enable annotation rendering/writing; new stage tests
and GUI follow completion of the whole B12 logic and visual assignment.

B12 `--prepare-output-stdio` receives Begin/ordered Source/ordered Pages/Finish
and mandatory EOF, with at most 128 KiB per input frame. Page batches adapt to
explicit-removal metadata; aggregate counts are bounded before retention. The
PDF-only writer emits reopened native facts and Ready only after closing its
output, and the parent requires EOF and actual zero exit. It never writes archive
files or DB rows, nor deletes arbitrary paths. The enclosing provider must reserve
and retain ownership of every failed partial target before dispatch. Modified AP,
burn, stamps, TIFF/mixed sources and full fidelity acceptance remain pending.
