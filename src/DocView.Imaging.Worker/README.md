# DocView.Imaging.Worker

Private win-x64 .NET 10 console host of Imaging. Launched only with `--stdio` by
ProcessPageRenderer. It has no WPF, database or integration dependencies. Reads
one little-endian Int32 JSON-length/request, then writes length/reply/BGRA. Stdout
is protocol-only; codec error text is not exposed. EOF closes PDFium. The parent
owns deadlines, Windows job limits and termination; the next request can restart
after a crash/cancellation. This is process isolation, not a security sandbox.

WPF build/publish copies this complete framework-dependent output and licenses
into `ImagingWorker/`. It requires the x64 .NET 10 runtime. Native PDFium assets
stay in this deployment unit. Real-process tests verify render/error recovery,
cancellation and timeout. Do not launch it as a user-facing application.
