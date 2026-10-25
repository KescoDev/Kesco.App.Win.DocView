# Targeted TIFF regressions

Run from the repository root in PowerShell 7 with .NET 10 SDK. No private corpus,
SQL server, GUI or ImagingWorker is needed for the default synthetic suite. The
runner builds only the referenced Imaging/test projects, explicitly sets the TIFF
backend, and passes `DocViewSkipPublishedWorkers=true`. Native is primary; Managed
is the additional compatibility check. It never runs the general test suite.

```powershell
& tools/validation/document-save-65/Run-TiffRegressions.ps1 `
  -Suite Synthetic -Backends Native,Managed `
  -OutputDirectory C:\Dev\StandRecovery-2026-10-25\tiff-regressions-synthetic-unique
```

Use a new absolute output directory each time. Each of the six sequential jobs
has a 180-second process-tree deadline. The directory contains stdout/stderr,
the exact arguments and outcome in `supervisor.json`, and `results.trx`; the final
`summary.json` is written only if all expected cases passed without skips.
`failure.json` preserves a job failure. These files are developer evidence, not
distribution content. No worker staging/build or database operation is involved.

| Project | Filter | Cases per backend |
| --- | --- | ---: |
| DensityTests | `FullyQualifiedName~TiffDensityTests\|FullyQualifiedName~TiffPaletteAdmissionTests` | 70 |
| MetadataTests | `FullyQualifiedName~YcbcrMetadataTests` | 21 |
| GrayJpegTests | `FullyQualifiedName~GrayJpegCompatibilityTests` | 15 |

The 70-case density set includes the existing linked palette-admission tests.
Metadata's 21 authored cases cover typed YCbCr metadata, q0 subset payload and
independent pixels, malformed metadata/chunks, whole passthrough and retained
transform refusals. All inputs are authored beneath each test's owned temporary
directory and cleaned up on disposal. The default projects contain no corpus test.

Gray JPEG's 15 authored cases cover the narrow Native full-page grayscale
normalization, complete strict strip decoding, damaged entropy and excluded
crop/flip/layer profiles. Managed tests explicitly expect typed refusal for the
three new transform cases; their PASS does not claim Managed gray-JPEG support.
The synthetic total is 106 cases per backend, with overlapping backend runs
reported separately rather than counted as distinct inputs.

For one backend, use `-Backends Native` or `-Backends Managed`. Equivalent direct
commands (replace `Native` with `Managed` for compatibility) are:

```powershell
$env:PSModulePath="$env:WINDIR\System32\WindowsPowerShell\v1.0\Modules"
dotnet test tools/validation/document-save-65/DensityTests/DensityTests.csproj -c Release -p:DocViewTiffBackend=Native -p:DocViewSkipPublishedWorkers=true --filter 'FullyQualifiedName~TiffDensityTests|FullyQualifiedName~TiffPaletteAdmissionTests' --logger 'trx;LogFileName=density-native.trx' --results-directory C:\Dev\StandRecovery-2026-10-25\density-native-unique --verbosity quiet
dotnet test tools/validation/document-save-65/MetadataTests/MetadataTests.csproj -c Release -p:DocViewTiffBackend=Native -p:DocViewSkipPublishedWorkers=true --filter 'FullyQualifiedName~YcbcrMetadataTests' --logger 'trx;LogFileName=metadata-native.trx' --results-directory C:\Dev\StandRecovery-2026-10-25\metadata-native-unique --verbosity quiet
dotnet test tools/validation/document-save-65/GrayJpegTests/GrayJpegTests.csproj -c Release -p:DocViewTiffBackend=Native -p:DocViewSkipPublishedWorkers=true --filter 'FullyQualifiedName~GrayJpegCompatibilityTests' --logger 'trx;LogFileName=gray-native.trx' --results-directory C:\Dev\StandRecovery-2026-10-25\gray-native-unique --verbosity quiet
```

## Explicit private corpus integration

`ActualPinnedJpegSubsetRetainsCompressedBytesAndIndependentConsumerPixels` lives
in the separate `CorpusIntegrationTests` project. The project links the same
metadata assertions; the integration filter selects only the corpus test, not
the linked authored tests. There is no default corpus path or implicit skip.

The required private fixture is the unchanged two-page `00011555.TIF` with SHA256
`6240849D56ECF666C0F9B661037944E89FC7B5B8F8FDB0659D1FE617D4CACFBA`.
Supply an absolute path to an authorized copy (at most 64 MiB). Do not add the
file to Git. The selected page is the second page, q0, yielding a real subset;
the test compares compressed strips, JPEG/color metadata and independent full
RGBA8/native frames, and checks that the source hash remains unchanged.

```powershell
& tools/validation/document-save-65/Run-TiffRegressions.ps1 `
  -Suite CorpusIntegration -Backends Native,Managed `
  -CorpusFixturePath C:\Dev\corpus\Files\00011555.TIF `
  -OutputDirectory C:\Dev\StandRecovery-2026-10-25\tiff-regressions-corpus-unique
```

The runner rejects an absent or wrong-hash fixture before starting dotnet. The
test independently requires an explicit absolute `DOCVIEW_C65_YCBCR_FIXTURE`
environment variable and fails if missing, absent or wrong-hash. Direct use:

```powershell
$env:PSModulePath="$env:WINDIR\System32\WindowsPowerShell\v1.0\Modules"
$env:DOCVIEW_C65_YCBCR_FIXTURE='C:\Dev\corpus\Files\00011555.TIF'
dotnet test tools/validation/document-save-65/CorpusIntegrationTests/CorpusIntegrationTests.csproj -c Release -p:DocViewTiffBackend=Native -p:DocViewSkipPublishedWorkers=true --filter 'Category=C65CorpusIntegration' --logger 'trx;LogFileName=corpus-native.trx' --results-directory C:\Dev\StandRecovery-2026-10-25\corpus-native-unique --verbosity quiet
Remove-Item Env:\DOCVIEW_C65_YCBCR_FIXTURE
```

The runner records exact expected test counts (70/21/15/1) to fail on empty discovery
or unintended selection. Update the count and this table together when adding
tests. Passing these regressions does not claim native archive-save acceptance,
arbitrary JPEG-stream completeness, YCbCr rotation/crop support or full A65 closure.
