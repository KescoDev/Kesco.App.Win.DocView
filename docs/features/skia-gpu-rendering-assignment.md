# B12 — Skia GPU preview rendering

User requirement (04.10.2026): attempt hardware rendering when a compatible GPU
is actually usable; otherwise render on CPU. This extends B12 before its acceptance.

## Implementation contract

- Keep Skia outside WPF/Core/Application. A worker-owned `SkiaPreviewRenderer`
  borrows an optional platform GL context, probes an actual Skia render target and
  pixel readback, and owns all GPU resources on the worker's single OS thread.
- Windows context adapter uses an invisible private WGL window/DC. Reject the
  generic software pixel format, unsupported contexts and failed probes. Do not
  select hardware by model name. Other platforms use CPU until their context
  adapter is supplied; the renderer and application contracts stay portable.
- Accelerate JPEG/PNG/BMP display scaling/orientation and bounded PDF/TIFF pixel
  permutations (orientation, flip, rotation). Native PDFium/TIFF decoding,
  annotation text layout, native output/save and monochrome conversion remain
  separate CPU/native operations. Do not claim GPU decoding or change file fidelity.
- No full-page cache is enabled. Limit display targets to PageProtocol bounds,
  GPU cache to 32 MiB, reject textures beyond driver limits. Avoid any allocation
  proportional to unbounded source dimensions. No polling, UI GL control or new
  rendering thread; the existing serialized worker owns execution and deadline.
- A failed initialization uses CPU. A detected lost context/draw/readback failure
  disables GPU for the renderer lifetime and redraws from the original input on
  CPU. Never return a partly rendered target. Cancellation is not a GPU failure.
- Native driver hangs/crashes are contained by the existing worker job/deadline;
  verify safe CPU recovery at the process transport boundary, not by catching
  AccessViolation in the desktop. No native GPU code is loaded by WPF.
- Diagnostics are closed backend/outcome codes, passed through the private reply
  to the application's ILogger. No driver strings, paths or document data in logs.

## Acceptance after all B12 logic and visual

Cover CPU-only machine, successful GPU probe, unsupported target size, failure
before/after drawing, lost context, repeat request after fallback, disposal and
thread affinity. Compare all TIFF orientations × rotations × flips with exact CPU
permutations. Compare scaled color/alpha raster samples with declared interpolation
tolerance. Exercise actual worker transport, cancellation and CPU retry after a
driver failure; a simulator does not establish real hardware compatibility.

Measure cold/warm small thumbnails and large bounded page renditions; include
upload/readback overhead, peak private memory and UI responsiveness. Run finite
supervised B12 GUI workflows on the available adapter and record whether GPU was
actually used. A CPU fallback on the VM is valid behavior, not a hardware test.

## Design sources

- [Skia canvas/context ownership](https://skia.org/docs/user/api/skcanvas_creation/)
- [SkiaSharp GRContext](https://learn.microsoft.com/en-us/dotnet/api/skiasharp.grcontext)
- [Windows pixel format flags](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-pixelformatdescriptor)

Existing SkiaSharp 4.153.1 and its notices remain pinned. No new third-party
dependency is required. WGL/GDI pixel-format setup is Windows infrastructure,
not GDI+ image processing; it does not leak into portable layers.

## Stand evidence / remaining

The stand is a Proxmox QEMU VM with CPU type `host`. The physical host's Ryzen
5700G iGPU is not exposed to this guest: Windows reports QEMU PCI `1234:1111`
with Microsoft Basic Display Driver plus Remote Display Adapter. Its isolated
native probe returns `CpuUnavailable` (78–152 ms on 04.10.2026); no accelerated
cases ran. Never classify this as successful hardware acceleration. All 42
selected backend/imaging/process/architecture tests passed, including bounded
double-timeout teardown, one CPU recovery and continued CPU requests afterward.
Real GPU lost-context/readback behavior, interpolation tolerance and throughput
still require a hardware-equipped machine; `DocView.ImagingFixtures probe-gpu`
runs the isolated 128 exact permutation comparisons there. No speedup is claimed.
