# Legacy clipboard compatibility probe

Run on an interactive Windows desktop (the probe replaces the clipboard with synthetic data):

```powershell
./tools/validation/docview-copy-60/Test-LegacyClipboard.ps1 -LegacyRoot C:/docView_migration/docView_old -Output C:/docView_migration/clipboard-proof-new
```

The .NET Framework fixture compiles the original Context.cs and ContextMode.cs unchanged. Employee is a stub with a null field value; no legacy database dependencies are loaded. It verifies in-process object identity, serialization failure, persisted clipboard advertisement and an independent Framework process receiving null for DocViewCopy but intact text. Failure of any expected observation returns nonzero. This is a focused contract reproduction, not execution of the complete legacy application.

Pass the generated `DocView.exe` as the optional third argument to MenuProbe60:

```powershell
MenuProbe60.exe C:/docView_migration/clipboard-menu-proof Legacy C:/docView_migration/clipboard-proof-new/DocView.exe
```

The WPF probe checks independent Framework reads after single-ID, name, multi-ID and HTTP/HTML copying. It compares Unicode text and HTML exactly and verifies that the unusable object format is not advertised. The probe only reads its own synthetic clipboard. BinaryFormatter is confined to this Framework test fixture; it is not added to .NET 10 product dependencies, switches or clipboard readers.
