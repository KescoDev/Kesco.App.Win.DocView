# Independent image quality validation

Revision43: current package results and acceptance boundaries are in [canonical B status](../../../docs/handoffs/gui-profiling-01/current-status.md). Historical bilinear reports retain their original pins. `Invoke-CompatibilityValidation.ps1` runs the separate small color/planar/PackBits/PDF matrix; it never substitutes for displayed-WPF or archive checks:

```powershell
& .\Invoke-CompatibilityValidation.ps1 -PackageDirectory C:\DocView\FrozenPackage `
  -FixtureDirectory .\compatibility-fixtures -RunnerExecutable .\Runner\Runner.exe `
  -OracleExecutable .\Oracle\Oracle.exe -EvidenceDirectory C:\DocViewEvidence
```

Use absolute executable paths when launching from another working directory. The toolkit is self-contained. Every package inventory is verified before execution; source fixtures are hash-checked before/after. Three PASS observations are required for a successful arithmetic mean. Oracle errors are ERROR, mismatched pixels are FAIL. TIFF color tolerance is zero for the aligned known blocks; PDF tolerance1 applies only to the predeclared analytical interior mask, excluding text and edge pixels. Arbitrary glyph, annotation and exported vector preservation remain separate gates.

This is an external mathematical oracle and a client of the existing profiling runner's bounded actual-worker probe. It contains no second production renderer, downsampler or logger. No new NuGet/third-party dependency: System APIs only, an owned TIFF fixture writer and exact integer pixel-overlap arithmetic. Self-contained distribution includes installed .NET LICENSE and ThirdPartyNotices.

Build on the development machine:

```powershell
$gui = & ..\gui-profiling-01\Build-ProfileBundle.ps1 -ArtifactDirectory C:\DocViewEvidence |
    Where-Object { $_.PSObject.Properties.Name -contains 'Directory' }
& .\Build-QualityToolkit.ps1 -GuiProfileBundleDirectory $gui.Directory -ArtifactDirectory C:\DocViewEvidence
```

Extract the resulting ZIP. No SDK is required on the domain machine:

```powershell
& .\Invoke-QualityValidation.ps1 -PackageDirectory C:\DocView\FrozenPackage -EvidenceDirectory C:\DocViewEvidence
& .\Oracle\Oracle.exe --self-test
```

One invocation reads 18 small deterministic TIFFs at three bounded target sizes, with three process-cold observations per case. It records actual output dimensions, per-channel area error, outcomes, individual wall times and arithmetic means. These are individual worker requests, **not three complete GUI runs**. OS cache is unchanged. Decoder error/timeout is retained; missing time is empty. Matching an area oracle is separate from successful decoding: the existing bilinear baseline can decode correctly while differing from the new quality reference. Timings include launch, IPC and process termination and are not pure library time.

Fixtures are 33x19 single-page uncompressed 1-bit/Gray8, MINISBLACK/MINISWHITE, with explicit DPI300x600, FillOrder1 and chunky planar configuration. They are mathematical correctness inputs, not a performance corpus, archive records or evidence of Wang/compressed/color/planar-RGB compatibility. Generator seed, normalized source samples, TIFF hashes and expected values are included; no existing file is overwritten.

Tolerance is fixed before observations: absolute channel error <=0.500001 for nearest-byte rounding. The area oracle never calls the production downsampler. It has closed-form line/coverage, mean-conservation, identity and polarity checks. Geometry self-tests independently cover crop, all quarter turns, both flips, separate DPI axes, zoom, scroll and known source/view coordinate pairs. Product geometry acceptance requires the declared units/order in A's handoff.

Actual-worker rendered pixels do not prove actual WPF viewport publication or stale-result protection. Those remain separate GUI/telemetry checks. Baseline bilinear and future area measurements stay separate; backend comparison requires the same frozen source/tree and quality policy and actual identity receipts. Missing backend identity, resources or publication correlation is UNKNOWN.

The original whole-GUI automation remains `gui-profiling-01`. Its route supports a private `SourceFile` on each bound document and `TemporaryExport=true` for actual one-page PDF publication/reopen/rendered-content checks in a unique owned directory. The existing source and archive are unchanged. Exact sampled-pixel equality is currently required; arbitrary PDF antialiasing tolerances and text/vector roundtrip acceptance need independent additional evidence.

New content probes reuse owned resource sampling (25 ms for short worker requests, 250 ms in GUI) and Windows Job accounting. CPU is aggregate assigned-process CPU, including startup/runtime/console; peak committed bytes are distinct from sampled working set. Short-lived work or metadata failures remain explicitly partial/UNKNOWN. No codec CPU is inferred. Failed content probes return a typed private ERROR receipt and exit1 without an unhandled-exception dialog.
