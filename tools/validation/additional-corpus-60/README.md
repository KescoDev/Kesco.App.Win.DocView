# Additional corpus validation

From the repository root:

```powershell
./tools/validation/additional-corpus-60/Test-Corpus60.ps1 -Backend Native
```

To diagnose Wang text with an explicitly known archive encoding:

```powershell
./tools/validation/additional-corpus-60/Test-Corpus60.ps1 -Backend Native -SourceCodePage 1251 -OnlyFile 00011562.TIF
```

The probe uses actual worker/import/render paths, enumerates annotations, renders all/hidden views, and verifies source hashes. It excludes unsupported extensions and the Logs subtree's non-document files. Review `corpus.json`: a refused file is recorded there and does not itself make the process exit nonzero. PNG evidence can contain private document contents; do not commit it.

The current application default is strict UTF-8 (65001), falling back to 1251 only for a text decoding error. Use `-SourceCodePage 65001` to exercise that policy. `Corpus60 --encoding` runs eight synthetic decoding/rewriting checks and fails on any assertion. The 1251 invocation above intentionally bypasses fallback for comparison.

`Corpus60 --archive <corpus> <corpus.json> <new-output-directory> <codepage-or-0> [production-jsonl]` copies files to an isolated archive layout and exercises ProcessPageRenderer. Optional log input supplies expected SQL page counts from PageCountMismatch diagnostics. This uses no live SQL. Use a new output directory per run. Mail remains a local pending-connector stub.
