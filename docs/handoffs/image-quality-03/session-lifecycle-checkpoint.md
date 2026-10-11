# Quality-03: private render session checkpoint

Work in progress; this is not the final quality handoff or a publication package.

The editor's unmodified `All` annotation view now renders sealed private lease requests through the existing `ProcessPageRenderer` serialized `--stdio` worker. Filtered or modified annotation plans retain the one-shot annotation host. Preparation/export boundaries are unchanged. The provider drains the render session before releasing its leases. Source handles and native documents are still closed between requests; this reuses the worker, not an open document or a full-page cache.

One process, one active request, the existing 20-second request deadline and 512 MiB worker job limit apply. Active cancellation stops the owned worker; queued cancellation does not stop another request. A worker crash produces the existing defined preview error and the next request starts a new worker. Unconfirmed termination retains tracking and prevents another worker from starting. Full-page cache remains OFF by default.

`QualityManagedSession2` and `QualityNativeSession2` each passed 14/14 tests without skips or forced supervisor cleanup. The real private renderer test proves PID/start-time reuse, an owned between-request crash, restart, equal pixels, confirmed exit and exclusive source access after disposal. Annotation producer diagnostics are tested through actual workers with both All and Hidden policies. An active-render crash and the remaining actual GUI lifecycle matrix still require evidence.

First same-worker Managed observation, existing read-only corpus, milliseconds:

| Case | One-shot | Persistent |
|---|---:|---:|
| 119 last thumbnail, 200 pages | 442 | 443 |
| 119 full page | 320 | 67 |
| 1000 last thumbnail | 318 | 44 |
| 1000 last full page | 368 | 58 |
| mega TIFF last thumbnail | 1734 | 1376 |
| mega TIFF full page | 1871 | 1234 |
| mega TIFF source ROI | 430 | 106 |
| 1000 PDF last full page | 343 | 55 |
| mega PDF full page | 876 | 554 |

All nine frame hashes match between modes. One-shot uses nine workers; persistent uses one. The first persistent request includes cold startup. The action wall combines process/IPC/decoder/pixel-hash costs, with exit observation additionally included for one-shot. It is not pure startup CPU time, whole GUI time or a statistical backend comparison. Both supervisors confirmed owned process exit and mutex release; source hashes are unchanged. Artifacts are `QualityManagedOneShot1` and `QualityManagedPersistent1` under the current owned evidence root recorded by `%TEMP%\DocView-A-ImageCorrections-run.txt`.

The corresponding first Native observation also matched all nine mode-to-mode frame hashes: 1000 last thumbnail 268 → 31 ms; mega TIFF source ROI 345 → 95 ms; mega TIFF full page 1234 → 910 ms; mega PDF full page 851 → 550 ms. Its cold first request was 1802 → 292 ms and must not be treated as a steady-state comparison (binary/filesystem startup effects are uncontrolled). Artifacts: `QualityNativeOneShot1`, `QualityNativePersistent1`. Both finite supervisors exited normally without forced cleanup, with nine versus one worker and unchanged source hashes.

`QualityManagedDetailFailure1` passed 44/44 geometry, view-model and coverage tests, including a genuine detail-render failure. The authorized overview survives, a safe visible detail error appears, identical demand does not retry in a loop, and explicit Refresh successfully recovers. The WPF surface exposes this detail status. `QualityManagedGuiBuildSession4` builds this latest surface successfully.

`QualityManagedGuiPdfMegaSession1` passed 12 actual WPF/real-worker checks on the existing eight-page mega PDF, including zoom detail, pan without replacing overview, latest rapid-pan region, rotated detail coordinates and owned close with unchanged source. Metadata/authorization are simulated (`Sql=false`); no domain acceptance is implied. The PDF region pixel oracle remains explicitly pending in the machine-readable result. Worker SHA256: `47B1A3E8555BA797D9BD9F0348AA27B6BC394DABFE4EC165E7E5BED245DB5722`.

The benchmark's `-Persistent` switch uses the established framing protocol and drains EOF at batch completion. Intermediate evidence explicitly records that the retained worker has not exited yet; successful final evidence requires confirmed exit. It does not retain source pixels across requests or claim SQL/domain acceptance.

Remaining implementation: normal preview source-detail path, latest-source GUI matrix for TIFF/PDF, independent PDF region reference, representative repeated measurements and immutable final Managed/Native packages. The frozen correction-02 packages and their recorded limitations remain unchanged.
