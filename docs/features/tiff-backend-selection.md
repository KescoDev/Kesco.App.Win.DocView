# Build-selected TIFF codec

`DocViewTiffBackend=Managed|Native` chooses one worker implementation at build time. Managed is the default and retains BitMiracle.LibTiff.NET 2.4.660. Native uses C libtiff 4.7.2 through internal typed ABI v1, statically linked to zlib 1.3.1 and libjpeg-turbo 3.1.1. An unavailable DLL, incompatible ABI or unsupported feature fails explicitly; there is no fallback to Managed.

```powershell
dotnet build src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj -c Release -p:DocViewTiffBackend=Managed
dotnet build src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj -c Release -p:DocViewTiffBackend=Native
./tools/tiff-backends/Build-TiffVariants.ps1 -Backend Both -Test
```

In Visual Studio use the MSBuild property through a local build configuration/command, or run `Build-TiffVariants.ps1 -Interactive` explicitly. Ordinary invocation is noninteractive and selects Managed. Managed needs no C compiler or native downloads. Native requires MSVC x64 and the Windows SDK; `Install-NativePrerequisites.ps1` installs build prerequisites. Pinned sources and CMake are downloaded by `Bootstrap-Native.ps1` with SHA256 verification. The LLVM portable toolchain is optional, not used by the MSVC build.

Each project isolates its `bin`/`obj` by backend, configuration and RID. Build selection propagates into referenced workers and publication. `DocView.exe`, `ImagingWorker`, `BrowserHost`, and `LegacyBrowserHost` keep their deployment names. Native TIFF stays in the image worker; common transforms, layer policy, sealed source validation and lossless raw-copy/container writing are shared. Physical edited samples are encoded by the selected codec without converting all output to RGBA8.

Native handles cap one libtiff allocation at 64 MiB and cumulative allocations at 128 MiB. These do not bound the entire process: external display/sample/tile buffers and the existing finite worker supervisor enforce separate limits. Callback exceptions are captured and rethrown after returning from C; managed delegates and callback state remain rooted through SafeHandle release. Unicode paths are opened through .NET streams with the existing source sharing policy. BigTIFF and expanded color management are unsupported. JPEG SIMD is disabled in this initial build; JPEG remains configured.

The binary `--tiff-backend-v1-stdio` worker command returns a length-prefixed JSON compiled identity including actual native ABI/version and configured codecs. Optional v1 typed diagnostics extend successful render headers and terminal preparation Ready headers. They contain an operation ID and monotonic frequency/ticks, never image buffers or paths. Metadata and read/decode calls are aggregated; transform/resample-with-decode and physical encode spans include their inner codec/metadata calls. **Do not add nested durations.** WorkerTotal includes request processing until snapshot, excludes response transmission. An absent stage is listed as missing, not zero. IO/decode are combined because the codec boundary does not independently measure them.

Read-only native file sessions duplicate the admitted .NET file handle and use bounded Win32 reads/seeks directly, preserving Unicode paths and FileShare admission. Bounded writers and memory streams retain exception-contained callbacks. The build wrapper explicitly terminates only supervisor-retained, PID/start-time/path/session-verified MSVC telemetry uploaders after the build command completes; this cleanup is recorded separately and is not reported as natural process exit.

Correctness and package identity must pass before comparing speed. Independent GUI profiling is agent B's task. Production save, SQL patterns, registry-first settings, cache OFF and schema checks OFF are unaffected.
