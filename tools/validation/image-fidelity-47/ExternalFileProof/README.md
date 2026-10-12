# External file / main editor proof

Windows desktop, .NET 10. Run from the checkout root. Uses an actual MainWindow and its actual local editing runtime/worker, synthetic archive/catalog metadata, no SQL and no IPC route to another instance. All source files are created inside the supplied private evidence directory.

```powershell
dotnet build src/DocView.Imaging.Worker/DocView.Imaging.Worker.csproj -c Release -p:DocViewTiffBackend=Managed
dotnet build tools/validation/image-fidelity-47/ExternalFileProof/ExternalFileProof.csproj -c Release -p:DocViewTiffBackend=Managed -p:DocViewSkipPublishedWorkers=true
& tools/validation/image-fidelity-47/ExternalFileProof/bin/tiff/Managed/Release/net10.0-windows/ExternalFileProof.exe C:\DocViewProof\external-managed Managed
```

Use `Native` in all three commands for the native TIFF worker; its normal native build prerequisites apply. The receipt includes the worker assembly and WPF assembly SHA256, host PID/start/session, 24 assertions and failures. Nonzero exit means failure. Window close joins the in-flight import and drains owned editor resources. The executable should also be supervised under a finite timeout in automated campaigns; do not terminate foreign workers or instances.

Assertions include CLI OpenFileLaunch, Cyrillic/spaces, directory path and selected file in the tree, main editor surface, actual first/last-page pixels, TIFF/PDF and PNG/JPEG/BMP, rotate/undo, Cancel/Discard, missing/sharing failure, duplicate normalized path, archive return/reopen, source-change invalidation and close during pending preparation. This is a focused route proof, not acceptance of archive save, fax, physical print or the larger fidelity benchmark.
