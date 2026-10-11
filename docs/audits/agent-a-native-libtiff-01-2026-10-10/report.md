# A-NATIVE-LIBTIFF-01 — scoped implementation and package verification

Product: `fc7334fe5e4011166d891a4f73f1ecbeea16abba`, tree `f694f03da2ef383992a54281ed04461469b50b8b`. Agent A, branch `codex/agent-a-native-libtiff-2026-10-10`. **Implementation and local correctness handoff complete; independent performance and production acceptance remain open.**

Managed remains the default; `DocViewTiffBackend=Native` selects the alternative C libtiff implementation at build time. No runtime fallback is provided. The narrow typed ABI v1 confines variadic libtiff APIs to C, roots stream callbacks, propagates managed callback failures after returning from C, uses SafeHandle ownership and per-handle allocation limits, and stays inside the existing imaging worker. Directory/tag/sample operations and physical tile encode use the selected backend. Shared source admission, transforms, Wang policies, classic container writing and raw compressed passthrough remain shared; raw copy is not reported as native encoding.

Native is pinned to libtiff 4.7.2, zlib 1.3.1 and libjpeg-turbo 3.1.1. The static `/MT` x64 shim was built with MSVC compiler 19.44.35229.0, toolset 14.44.35207, SDK 10.0.26100.0 and CMake 4.1.2. JPEG SIMD is disabled. Native runtime dependencies exclude BitMiracle; tests deliberately retain it as an independent decoding oracle. Build/restore/output isolation includes backend, project, configuration and RID; publication explicitly retains its graph-wide RID context when the SDK removes RuntimeIdentifier from library references.

## Verification

The focused matrix contains 91 cases per backend, no skips: 34 new backend checks and 57 affected existing regressions. The final source runs and immutable receipts are summarized in `report.json`. Both package inventories were rehashed; compiled identities, source/tree, private .NET 10.0.12 runtime, no DeploymentProbe and Native DLL placement were verified. Managed → Native → Managed builds succeeded without cleaning or reusing another backend's worker. Invalid backend selection fails explicitly.

| Area | Evidence / scope |
|---|---|
| Physical precision | 1/2/4/8/16-bit unsigned samples, both endian forms, crop/rotation/DPI, 16-bit RGB/alpha channel preservation; independent reopen |
| Display codecs | Palette, alpha, planar RGB, PackBits, CCITT G3/G4, JPEG, Deflate; lossless pixels exact, JPEG tolerance declared beforehand at 3/255 per channel |
| Existing paths | Orientation 1–8, partial strips/tiles, mixed TIFF/PDF/raster output, source preparation, Wang maintenance, worker IPC and local disk output |
| Negative cases | Truncation, cyclic IFD, oversized dimensions, actual oversized decoded strip, BigTIFF rejection; Native missing/wrong-architecture DLL gives finite failure without fallback |
| Ownership/resources | Repeated sessions, exclusive source reopen, persistent actual worker, loaded Native module identity, cancellation at an incomplete IPC request and finite owned-process termination |
| GUI | Actual production ThumbnailLane/DocumentEditorSurface with published workers; 119/200-page, 1000-page, eight 192 MP page fixtures, eight checks per run per backend |
| Existing heavy corpus | Nine cases each on original moved TIFF/PDF files; page counts, bounded frames, source preservation; all nine frame SHA256 values equal across backends |

GUI checks cover scrolling beyond the former eight-thumbnail boundary, the final page, grid on width change, rapid scroll/full-page navigation, real editor frames and retention of other thumbnails through selection, rotate, undo and zoom. The host explicitly simulates metadata/authorization, does not connect to SQL, and discards private drafts. This is control/worker correctness, not acceptance of the complete shipped application's domain/save routes. The unchanged pre-native worker from product `538610d1` also passed the 119 route through this current harness; it is not an unchanged whole-shell GUI benchmark.

User corpus: `C:/docView_migration/docview-img-perf-ce82781169ee4b4695c9bf9017a01208/corpus`. No new benchmark corpus was generated. GUI opened matching existing archive copies of TIFF images 7/425/426. Original bytes stayed unchanged; no archive save or source overwrite was attempted. Full-page mega render means a bounded 1200-pixel preview of the full 192 MP page, not allocation of a 192 MP display frame.

## Diagnostics and retained failures

Both backends report actual cached process identity and schema-v1 monotonic per-request stages. Metadata, combined read/decode, transform, annotations, encode and worker total have explicit observed/missing boundaries. Transform and worker totals are inclusive; aggregate flags retain any inclusive interval. Nested durations are not additive. WorkerTotal ends at snapshot and excludes response transmission/teardown. I/O and codec decode are combined, not independently attributed. Content render logs validate bounded typed diagnostics; editing-parent forwarding is outside A's scope.

Five alternating warmed measured/unmeasured decode pairs, allocations, handle counts and raw timings are retained in each final TRX and JSON aggregate. Typical stable diagnostic allocation difference is 1272 bytes per small decode; first/GC-affected samples vary. Timings are noisy and are not a GUI benchmark or a speed verdict.

One Managed full-suite invocation failed its process-wide handle threshold (`430 → 435`, allowance 4). The isolated unchanged test passed (`407 → 407`), then the unchanged complete matrix passed. The failure remains in evidence; the threshold was not relaxed. This observation does not establish the cause of the extra handles. Worker-session tests and exclusive source reopen provide additional direct ownership checks.

An earlier malformed-strip fixture declared a bad compressed byte count but remained decodable by Managed. It was corrected to exercise a genuinely oversized decoded strip; no codec policy was weakened to force agreement. Earlier native transitive DLL placement and publish restore-context failures were fixed and independently rechecked. Incomplete failed publication directories were preserved and are not handoff packages.

Initial evidence under a private TEMP directory disappeared during work. Early console results/committed initial notes survive, but those missing raw files are not cited as available final acceptance evidence. Final reruns are retained outside TEMP at `C:/docView_migration/artifacts/DocView-A-NativeTiff-eb185454126d4e25a09863fe715dd33b`; see immutable hashes in `report.json`. Compiler telemetry cleanup is separately recorded and only targets retained owned vctip children with matching PID/starttime/path/SessionId. Final invocations report drained process trees and finally-released unique Local guards; they do not reserve the stand for another agent.

## Open acceptance gates and limitations

1. B's five complete GUI benchmark routes per backend and whole-app UI/performance audit; no Native winner recommendation yet.
2. Real production/domain and native SQL/archive-save acceptance are not inferred from this codec task. SQL patterns/settings, cache default OFF, schema checks OFF and protected source remain unchanged.
3. BigTIFF and expanded color management remain unsupported. Old JPEG is configured but lacks a representative correctness fixture. JPEG SIMD is disabled in this toolchain build.
4. Existing physical-transform admission is 128 MP. Mega preview/crop validation does not admit full 192 MP physical rewriting.
5. Cancellation proves worker-process containment at an IPC stall after codec work, not preemption of a synchronous libtiff call inside the process.
6. Editor-parent diagnostic forwarding and complete production-shell GUI timing require their respective owner's integration/evidence.

The available A implementation is ready for scoped coordinator review and B's independent comparison. [Immutable package handoff and commands](../../handoffs/native-libtiff-01/final-handoff.md). No foreign processes/data, protected `DocumentEditingHostService.cs`, legacy source, SQL schema or registry values were changed.
