<# .SYNOPSIS Exports allowlisted numbers/hashes and typed failure evidence, never raw native output or document contents. #>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ArtifactRoot,[Parameter(Mandatory)][string]$SummaryDirectory,
      [Parameter(Mandatory)][string]$OutputDirectory,[string]$Status='IN_PROGRESS',[string]$FinalValidationDirectory)
$ErrorActionPreference='Stop'
$repository=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifact=[IO.Path]::GetFullPath($ArtifactRoot)
if(-not $artifact.StartsWith([IO.Path]::GetTempPath(),[StringComparison]::OrdinalIgnoreCase)){throw 'Private TEMP required'}
$baseline=Join-Path $artifact 'source'
$environment=Get-Content -LiteralPath (Join-Path $artifact 'environment.json') -Raw -Encoding UTF8|ConvertFrom-Json
$runs=Get-Content -LiteralPath (Join-Path $SummaryDirectory 'runs.json') -Raw -Encoding UTF8|ConvertFrom-Json
$binaryReceipts=@(Get-ChildItem -LiteralPath $artifact -Filter binary-hashes.json -Recurse -File | ForEach-Object{
    [pscustomobject]@{PrivateRun=($_.Directory.Parent.Name);Mode=$_.Directory.Name.Replace('lease-','');Hashes=(Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8|ConvertFrom-Json)}
})
$sourceFiles=@('src/DocView.Application/DocumentEditingSession/EditingRenditionCache.cs',
    'src/DocView.Application/DocumentEditingSession/DocumentEditingSession.cs',
    'src/DocView.Presentation.Core/DocumentEditorViewModel/EditorViewportLoadCoordinator.cs',
    'src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditorViewModel.cs',
    'src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditorViewModel.Thumbnails.cs',
    'src/DocView.Presentation.Wpf/DocumentEditor/EditorThumbnailLane.cs',
    'src/DocView.Presentation.Wpf/DocumentEditor/EditorFrameImage.cs',
    'src/DocView.Imaging/Tiff/TiffPageDecoder.cs',
    'src/DocView.Imaging/Preparation/SourcePreparationDecoder.cs',
    'src/DocView.Imaging/Pdf/PdfNativeGeometry.cs')
$sourceHashes=@(foreach($relative in $sourceFiles){$file=Join-Path $baseline $relative;if(-not(Test-Path -LiteralPath $file)){throw 'Pinned evidence source missing'};[pscustomobject]@{Path=$relative;Sha256=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash}})
$toolHashes=@(Get-ChildItem -LiteralPath $PSScriptRoot -Recurse -File | Where-Object{$_.FullName -notmatch '[\\/](bin|obj)[\\/]' -and $_.Extension -in @('.cs','.csproj','.ps1')} | ForEach-Object{
    [pscustomobject]@{Path=$_.FullName.Substring($repository.Length+1).Replace('\','/');Sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}
})
$preparedPath=Join-Path $artifact 'prepared-verification.json'
$prepared=if(Test-Path -LiteralPath $preparedPath){Get-Content -LiteralPath $preparedPath -Raw -Encoding UTF8|ConvertFrom-Json}else{$null}
$preparedCurrent=$null -ne $prepared -and $prepared.Success
if($preparedCurrent){foreach($file in $toolHashes){$match=@($prepared.SourceHashes|Where-Object Path -eq $file.Path);if($match.Count -ne 1 -or $match[0].Sha256 -ne $file.Sha256){$preparedCurrent=$false;break}}}
$preparedStatus=if($preparedCurrent){'PASS; current tool source hashes verified'}else{'Pending current-source preparation'}
$finalValidation=$null
if($FinalValidationDirectory){
    $finalPath=[IO.Path]::GetFullPath($FinalValidationDirectory)
    if(-not $finalPath.StartsWith($artifact+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Final validation must stay inside private artifact root'}
    $finalValidation=Get-Content -LiteralPath (Join-Path $finalPath 'final-validation-receipt.json') -Raw -Encoding UTF8|ConvertFrom-Json
}
$failedTrials=@(Get-ChildItem -LiteralPath $artifact -Filter first-failure.json -Recurse -File | ForEach-Object{
    $value=Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8|ConvertFrom-Json
    [pscustomobject]@{PrivateRun=$_.Directory.Parent.Name;Mode=$_.Directory.Name.Replace('lease-','');FailureType=$value.FailureType;Phase=$value.Phase;HResult=$value.HResult;InnerType=$value.InnerType;InnerHResult=$value.InnerHResult;NativeErrorCode=$value.NativeErrorCode;FixedCode=$value.FixedCode;Category=$value.Category;CaseStarted=$value.CaseStarted}
})
$admissions=@(Get-ChildItem -LiteralPath $artifact -Filter 'headroom-rejection-*.json' -Recurse -File|ForEach-Object{
    Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8|ConvertFrom-Json
})
$fixtures=Get-Content -LiteralPath (Join-Path $artifact 'corpus.json') -Raw -Encoding UTF8|ConvertFrom-Json
foreach($fixture in $fixtures){if((Get-FileHash -LiteralPath (Join-Path $artifact ('corpus/'+$fixture.Name)) -Algorithm SHA256).Hash -ne $fixture.Sha256){throw 'Final corpus changed'}}
$untrackedHash=(Get-FileHash -LiteralPath (Join-Path $repository 'DocumentEditingHostService.cs') -Algorithm SHA256).Hash
if($untrackedHash -ne '3EBE6FE72D69E16CE8ACE151578C25E84B334C952D39A038AB8C54FDDE48A9AA'){throw 'User file changed'}
$retained=Get-Content -LiteralPath (Join-Path $artifact 'retained-trial-files.json') -Raw -Encoding UTF8|ConvertFrom-Json
$selfChecks=@(Get-ChildItem -LiteralPath $artifact -Filter self-check-evidence.json -Recurse -File|ForEach-Object{Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8|ConvertFrom-Json})
$receipt=[ordered]@{
    Task='A-IMG-PERF-01';AuditStatus=$Status;Branch='codex/agent-a-b15-b18';TaskHead='6ba19f7c8b391b277f58d528f2725f452111e571'
    ProductBaseline='2c02b540d599e7bebb695ae05d3bc891da826570';ProductTree='823b6b27eb00c7557e10ec0a5ddf31f3c70c9847'
    ProductFilesChanged=$false;UserUntrackedFilePreservedSha256=$untrackedHash;AlternativeLibraries='Deferred by user';SqlAccess=$false;SchemaChecksRun=$false
    Environment=[ordered]@{Os=$environment.Os;Cpu=$environment.Cpu;Vm=$environment.Computer;Storage=$environment.Storage;Gpu=$environment.Gpu;Sdk='10.0.401';Runtime='10.0.12';Configuration='Release win-x64';RenderBackend='CPU';ActualWpfDpiScale=1.0;WindowDip='1200x800';ThumbnailLaneDip=150;RealizedVisibleRows=5}
    Config=[ordered]@{FullPageCacheDefault=$false;FullPageOn='Separate explicit labelled experiment';FullPageBytes=128MB;FullPageEntries=8;ThumbnailBytes=16MB;ThumbnailEntries=64;OuterJobBytes=1GB;OuterJobProcesses=16;DecoderJobBytes=512MB;DecoderJobProcesses=1;SupervisorDeadlineSeconds=900;WrapperDeadlineSeconds=960;AdmissionRamKiB=2621440;AdmissionDiskBytes=10GB;SampleMilliseconds=25;LegacyPdfThumbnailDpi=18;LegacyPdfPageDpi=200;SourceTiffDpi='150 grayscale / 300 color';MaxOutputPixels=4000000}
    Libraries=@([ordered]@{Name='BitMiracle.LibTiff.NET';Version='2.4.660'},[ordered]@{Name='PDFiumCore';Version='155.0.8044'})
    Guard=[ordered]@{Commit='438ee53';GitBlob='974e976e9e10a3ee3d4c63f3354284cfb416d845';Sha256='69C4B911D4ADB8A4B2C11A3867A0E9F33A939E2CC8F971FA4100D825C503B994';Mutex='Local\DocView.AgentAB.StandLease';Modified=$false;CurrentSessionUnreadableRunner='Refused';ForeignSessions='Excluded by unchanged guard'}
    Corpus=$fixtures;SourceHashes=$sourceHashes;ToolHashes=$toolHashes;PerRunBinaryHashes=$binaryReceipts
    InitialBinaryHashes=(Get-Content -LiteralPath (Join-Path $artifact 'first-binaries.json') -Raw -Encoding UTF8|ConvertFrom-Json)
    InitialBinaryHashProvenance='Initial build capture; corpus/self-check/measure/first UI lack separate prelaunch manifests. Do not infer exact per-run harness hash from this capture. Later runs have independent prelaunch manifests.'
    Runs=$runs;FailedTrials=$failedTrials;HeadroomRejections=$admissions;TimerSelfChecks=$selfChecks
    Preparation=$prepared;PreparationMatchesCurrentSources=$preparedCurrent;FinalValidation=$finalValidation
    Verification=[ordered]@{FocusedFormat=$preparedStatus;FocusedFormatVerify=$preparedStatus;MeasurementReleaseBuild=$preparedStatus;SupervisorReleaseBuild=$preparedStatus;FullPageCacheOn=if($finalValidation){'See final validation CacheOutcomes and per-run product FAIL evidence'}else{'Pending VM headroom'};CapacityContract=if(@($runs|Where-Object{$_.Mode -eq 'cache-contract' -and $_.MeasurementSuccess -and $_.LeaseSuccess}).Count){'PASS'}else{'Prepared; execution pending VM headroom'};FullSuite='Not run: audit scope';B15B18Matrix='Not run: audit scope';PixelFidelity='86 LZW frames / 27 complete strips / 2 independent known streams / 5 malformed refusals; independent WIC color grid';Profiler='Unavailable: dotnet-trace/counters absent; no stack profiler run'}
    ProductFailures=@('Mega PDF editor source preparation: four positive FAIL retained','Rapid A->B->A: missing frame despite available editable open owner; attempted equals desired; explicit diagnostic Refresh restores frame')
    ArtifactRetention=[ordered]@{RawArtifactsOutsideGit=$true;RecursiveCleanup='Automatic approval review rejected: blocked by policy';RetainedFailedTrialFiles=$retained;LatestOwnedProcessExit='See per-run normal exit, remaining zero and lease proof; failed trials never labelled PASS'}
    FinalHeadroom=[ordered]@{FreePhysicalMemoryKiB=(Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory;FreeDiskBytes=(Get-PSDrive C).Free}
    Commands='tools/performance/document-image-editor/README.md';P95='nearest rank, valid N>=20 only';SampledMaxima='25ms observation; not continuous peaks';JobIo='All owned process I/O including pipes, not only disk';RawPathsAndDocumentContents='Not exported'
}
$null=New-Item -ItemType Directory -Path $OutputDirectory -Force
$receipt|ConvertTo-Json -Depth 16|Set-Content -LiteralPath (Join-Path $OutputDirectory 'receipt.json') -Encoding UTF8
Copy-Item -LiteralPath (Join-Path $SummaryDirectory 'baseline.csv') -Destination (Join-Path $OutputDirectory 'baseline.csv')
[pscustomobject]@{Status=$Status;Runs=$runs.Count;FailedTrials=$failedTrials.Count;Fixtures=$fixtures.Count;FinalSourceHashesValidated=$true;UserUntrackedFilePreserved=$true}|ConvertTo-Json
