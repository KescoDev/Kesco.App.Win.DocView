# DocView.ImagingFixtures

Development-only generator and measurement tool. Does not ship with WPF.
`create <new-directory>` writes six synthetic PDF/TIFF files and a SHA-256 manifest;
content may be redistributed. `measure <file>` renders four 1600-edge frames;
`measure-full <tiff>` measures the full-raster baseline on this RGB corpus only.
Results include wall time, managed allocations, pixel SHA-256 and process peak
working set. They exclude UI/SQL/IPC and are not a production-corpus benchmark.

`create-stress <new-directory>` creates a 200-page LZW grayscale TIFF with
deterministic scan-like noise: 116,737,622 compressed bytes at 1200x1600 per page.
`measure-worker <worker-exe> <archive-root> <image-id> <report-json>` uses the real
ProcessPageRenderer/job/IPC: random access, all 200 pages, zoom, cancellation after
IPC flush, restart and shutdown. Records separate codec/total timings, peak worker
working set, sampled private bytes, all-page pixel hash and source integrity.
This second measurement includes IPC but excludes SQL/WPF and uses warm OS caches.
Reports and corpus files remain outside Git; see docs/performance/tiff-100mb.md.

Tests use the generator for independent corner/color references. `--stdio` is a
deliberately unresponsive test adapter: it records its PID beside the requested
test file, then waits for more input. Only ProcessRendererTests uses that mode to
prove active cancellation/deadline kills the owned child. Never configure it as
the application's decoder.
