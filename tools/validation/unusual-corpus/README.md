# Read-only TIFF/PDF corpus check

Build the selected existing backend, then run the finite worker probe:

```powershell
dotnet build src/DocView.Imaging.Worker/DocView.Imaging.Worker.csproj -c Release -p:DocViewTiffBackend=Native
py tools/validation/unusual-corpus/probe.py --worker src/DocView.Imaging.Worker/bin/tiff/Native/Release/net10.0/win-x64/DocView.Imaging.Worker.exe --output C:/docView_migration/artifacts/corpus-new-run --corpus C:/docView_migration/additional_corpus/test_pdf_stamps --corpus C:/docView_migration/additional_corpus/tiff_problem --all-pages
```

The output directory must be new and outside every input corpus. Preparation uses
exclusive private copies there, and only those exact files are removed afterward.
Original hashes are checked before/after. All pages are inspected with `--all-pages`;
otherwise only the first page is rendered. Each request starts one owned worker,
with a 20-second timeout, kill and reap; requests are sequential. Render size is
bounded to 512×512. No database, WPF application, mail, browser or save workflow runs.

`results.json` records preparation, full preview, base thumbnail, layer counts,
geometry, recovery-warning flags and pixel hashes. Private annotation labels,
text and appearance bytes are never written to the report. File names and hashes
remain local evidence; do not commit business documents or this raw corpus report.
Default code page 65001 matches the application (strict UTF-8 with the existing
Windows-1251 fallback); `--source-code-page` can select another explicit profile.

To check Managed, replace `Native` with `Managed` in the build property and worker
path. The same probe also accepts the worker inside a published package.
