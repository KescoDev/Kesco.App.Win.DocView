# Archive person publication race verifier

This is a headless STA verifier of the actual `DocumentSaveWindow` adapter, actual Save/person view models,
and actual OK Click handler. It never calls `Show`, creates a tested Window HWND, or uses desktop input.
All directory/history/review ports are controlled in memory. Native save, admission, journals, dispatch,
files and provider mutations are denied and counted. The initial source is an inert registration identity.

The suite checks nine deterministic cases: delayed-history fast OK for hint, single Find and the common
chooser-acceptance stage; history failure; a reused Core channel consumer; duplicate history/stable order;
chooser Cancel; owner close before acceptance; and owner close during history. TaskCompletionSource gates
hold the history/read providers. No delay is used as proof that publication happened.

The chooser case supplies the returned rows under the real intent gate to the same actual acceptance
method called by `PickPersonsAsync`. It does **not** exercise a shown LookupWindow, native GUI or focus.
Those remain separate root-coordinated acceptance checks. Headless adapter PASS is not visual PASS.

Run only after the coordinated explicit Native product/helper build. The project requires its first restore.

```powershell
dotnet restore tools/validation/visual-parity/ArchivePersonPublication/ArchivePersonPublication.csproj `
  -p:Configuration=Release -p:DocViewTiffBackend=Native -p:DocViewSkipPublishedWorkers=true
dotnet build tools/validation/visual-parity/ArchivePersonPublication/ArchivePersonPublication.csproj `
  -c Release -p:DocViewTiffBackend=Native -p:DocViewSkipPublishedWorkers=true --no-restore
dotnet tools/validation/visual-parity/ArchivePersonPublication/bin/tiff/Native/Release/net10.0-windows/ArchivePersonPublication.dll `
  'C:\Dev\StandRecovery-2026-10-27\<owned-fresh-directory>\person-publication.json'
```

Root may use `BuildProjectReferences=false` only after building the reviewed WPF product separately.
The receipt pins the executed helper/product binaries and marks its exact coverage and no-GUI scope.
