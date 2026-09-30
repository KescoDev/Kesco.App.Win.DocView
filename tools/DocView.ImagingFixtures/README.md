# DocView.ImagingFixtures

Development-only generator and measurement tool. Does not ship with WPF.
`create <new-directory>` writes six synthetic PDF/TIFF files and a SHA-256 manifest;
content may be redistributed. `measure <file>` renders four 1600-edge frames;
`measure-full <tiff>` measures the full-raster baseline on this RGB corpus only.
Results include wall time, managed allocations, pixel SHA-256 and process peak
working set. They exclude UI/SQL/IPC and are not a production-corpus benchmark.

Tests use the generator for independent corner/color references. `--stdio` is a
deliberately unresponsive test adapter: it records its PID beside the requested
test file, then waits for more input. Only ProcessRendererTests uses that mode to
prove active cancellation/deadline kills the owned child. Never configure it as
the application's decoder.
