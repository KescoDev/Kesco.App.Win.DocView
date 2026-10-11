# A-NATIVE-LIBTIFF-01: immutable package handoff

Product pin: `fc7334fe5e4011166d891a4f73f1ecbeea16abba`, tree `f694f03da2ef383992a54281ed04461469b50b8b`. Managed remains the default. Do not merge a moving branch ref to obtain this product.

| Backend | Immutable directory | ZIP SHA256 |
|---|---|---|
| Managed | `C:/docView_migration/publish/DocView-Tiff-Managed-20261011-010915` | `5B9C4822901566E83C99432A69684A14C59AA0D06809C95EBCAB003120B9A6F7` |
| Native | `C:/docView_migration/publish/DocView-Tiff-Native-20261011-010915` | `3C023162C0B57DDEBB464A5D594B6F9977BC104B0F97B116D6F3528CCB2A23F2` |

Both directories have `DocView.exe`, one private shared .NET 10.0.12 runtime, sibling worker/browser apphosts, licenses, SBOM, source/tree receipts and complete file inventories. DeploymentProbe is absent. Adjacent `.tiff-manifest.json` and `.sha256` sidecars provide actual compiled identity, capabilities, measurement schema and archive hash. Package inventories were independently rehashed after publication. Native DLL exists only under `ImagingWorker`, never in the UI root; Native worker dependencies exclude BitMiracle. These supersede the preserved `20261011-002333` comparison candidates.

Actual worker hashes: Managed `7089304FB1AC04CB794BC4022CF0D62600D702C1774250C6E1DA0A5F53F8AADA`; Native `B0FA12802FA65404329CE15F77F0C0348126FE8F07E8816A7C2B5F82CE11CA21`. Native reports ABI 1 and C libtiff 4.7.2; Managed reports 2.4.660.0. No runtime fallback or registry switch selects a codec.

## Reproduce

```powershell
# Managed is the noninteractive default. Use a fresh TEMP invocation directory.
& tools/tiff-backends/Build-TiffVariants.ps1 -Backend Managed -Test
& tools/tiff-backends/Build-TiffVariants.ps1 -Backend Native -Test
# Explicit menu only when requested:
& tools/tiff-backends/Build-TiffVariants.ps1 -Interactive
```

Native prerequisites are installed on this stand. For another build machine, the administrator script is `tools/tiff-backends/Install-NativePrerequisites.ps1`; then run `Bootstrap-Native.ps1` and `Build-NativeShim.ps1`. Pinned portable CMake/source downloads are verified by SHA256. MSVC v143 x64, compiler 19.44.35229.0, toolset 14.44.35207, Windows SDK 10.0.26100.0 and static `/MT` are recorded in the package's native receipt. JPEG SIMD is disabled. The shipped shim imports only KERNEL32.dll, so it does not need a separately installed VC runtime.

Use `Invoke-TiffTask.ps1` for finite owned Build/Test/Publish/BuildGui/Gui/CorpusSmoke invocations. `Gui -ExistingFixture` accepts the three existing fixture descriptors in the evidence directory; `CorpusSmoke -CorpusDirectory` uses the moved corpus below. All invocations release their unique Local guard in finally and retain own-process identities/exit observations. No shared stand reservation is used.

## Existing corpus and scope

The user moved the existing corpus to `C:/docView_migration/docview-img-perf-ce82781169ee4b4695c9bf9017a01208/corpus`. No new performance corpus was generated. TIFF/PDF sources were read-only and rehashed after use. GUI checks opened matching existing archive copies: image 7 for DV-TEST-119/200 pages, image 425 for 1000 pages, image 426 for eight 12000x16000 pages. This is not a new SQL mapping claim for images 425/426.

Each final package passed three GUI runs, eight checks each, and nine actual-worker TIFF/PDF corpus cases; all nine frame hashes match across backends. GUI host uses the actual production thumbnail/editor controls and published worker, with explicitly simulated metadata/authorization and SQL disabled. It verifies scrolling beyond eight thumbnails, last page, width grid, rapid navigation/full page, and retention of other thumbnails through selection/rotate/undo/zoom. Drafts were discarded, archive save was not invoked.

The original pre-native worker from package `DocView-win-x64-shared-20261010-214035`, product `538610d1e42a8366bf166190b6a40bef83f10aec`, passed the same 119 GUI checks. This is an unchanged codec-worker baseline with the current control harness, not an unchanged whole-application GUI baseline.

## Remaining acceptance gates

The scoped implementation/package handoff is ready for B. B's five complete GUI benchmark routes per backend, whole-app UI/performance audit and real production/domain acceptance remain separate gates. No speed winner is claimed from the corpus smoke timings. BigTIFF and expanded color management remain unsupported; old JPEG is configured but lacks a representative fixture. The existing 128 MP physical-transform admission limit is unchanged; 192 MP preview/crop checks do not prove full-page physical rewrite. Worker total and transform intervals are inclusive; nested times must not be summed. Render logs forward typed diagnostics; editing-parent diagnostic forwarding is outside A's ownership.

See [full report](../../audits/agent-a-native-libtiff-01-2026-10-10/report.md) and `report.json` for correctness evidence, retained failure history and diagnostic overhead samples.
