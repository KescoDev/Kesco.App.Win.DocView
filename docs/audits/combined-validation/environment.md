# MERGE-VAL-01 environment

Date: 2026-10-06. Checkout: the modern DocView repository, branch
`codex/docview-rewrite`, baseline `8da6d3a18045e0b3f805866e83f8a917b9a61bd9`.
Both source input tips were checked with `git merge-base --is-ancestor` (exit 0).
No legacy checkout edits, cross-agent reset, push, submodule or tag changes.

## Actual prerequisites

- Windows test VM: Windows NT 10.0.26100.0, x64; .NET SDK 10.0.401,
  runtime 10.0.12. CPU fallback is admitted; hardware GPU parity is not claimed.
- Fresh Release solution clean/build, single MSBuild node; zero errors/warnings.
  After the corrupted artifact was preserved, the final solution was cleaned and rebuilt at cc34d2d in 37.85 seconds, zero errors/warnings; Debug driver rebuilt in 2.14 seconds.
- UI automation driver freshly built in Debug, matching its existing launcher.
  The application and BrowserHost/ImagingWorker used by GUI scenarios are Release.
  Earlier driver self-test passed; final probe passed again after the user opened the Nick session. Semantic UIA works; the initial native ALT+F4 shell
  check was refused by Windows foreground policy and is recorded in findings.
- Local SQL Server Developer stand, Windows integrated authentication, imported
  `Документы`, `Справочники`, `Инвентаризация`; synthetic marker `DOCVIEW-TEST-v1`,
  140 documents and a stand employee bound to the current Windows identity.
  No connection string/credential values are included in evidence committed here.
- Existing native PDF/TIFF corpus at the authorized TestArchive stand, including
  the compressed 200-page TIFF of 116,737,622 bytes. No corpus recreation/reseed.
- Existing local SMB save simulator is tested separately from NTFS performance.
  Production archive parity and remote SMB throughput are not inferred.
- C: is NTFS. Preflight free space: 74,231,279,616 bytes; after full/focused tests:
  73,707,257,856 bytes. Benchmark inputs and output are native files, not fake buffers.
- Child test environment enables both documented opt-ins:
  `DOCVIEW_TEST_SQL=1`, `DOCVIEW_TEST_SAVE_STAND=1`. Production send paths are not used.

## Evidence and binary identity

Raw TRX, first failures, stdout/stderr, process receipts, screenshots and GUI
states remain under `%TEMP%\docview-combined-8da6d3a-224790d5`. The local private
pointer is `%TEMP%\docview-combined-evidence-path.txt`. Screenshots are not committed.
These are development stand artifacts, not sensitive-safe production logging inputs.

SHA-256 of the final binaries built from `cc34d2d` (full tested SHA recorded in handoff):

| Assembly | SHA-256 |
| --- | --- |
| DocView.SchemaGuard.dll | `A1CE900CE02B55062540D5EF91CE06E0204FEED8C024EC859B7031601820FC4C` |
| DocView.UiAutomation.dll | `74EFEB86325AC0458E468070A15B2E6EF13DCCB6CB2F614E2B739EBC60808C20` |
| DocView.Tests.dll | `E4BD5FDD615F621F23168441824690028FBC8B4F023AB7504D6FC149977C3F99` |
| DocView.Browser.Host.dll | `6912B547F46BCB97BF6E31FD596D88F1760232524F24056B18D89FBCD46BDC77` |
| DocView.Imaging.Worker.dll | `4391C9DC316A0E4BEC523FEA716D43B1FF0ACBC92A90E4148564E5789DF6B97E` |
| DocView.Presentation.Wpf.dll | `A67453EFA0F158B66BAA44DFD645555CA24A553F371F14F051EED57E2E096784` |

Four production files and five C# test files plus a collection definition are corrected, with supervised GUI
tool updates enumerated in findings. Every final test/GUI run uses these freshly
built combined binaries; no published or other-branch binary is substituted.
The later evidence commit changes documentation only. Packaging/self-contained
publication is outside this validation checkpoint.
After final full/risk repeats and all final GUI runs, a read-only
stand receipt found 140 documents, 140 work rows, 140 rights, three fixture
employees and zero notification registrations. C: free space was 72,455,811,072
bytes. Fixture-specific SQL tests additionally verify their own captured
settings/activity/read marks and cleanup; these counts are not a full-database
byte-for-byte comparison or schema check.
The final 97ad3bd commit changes only the EditorConflict PowerShell assertion.
All six compiled hashes above were rechecked after GUI testing and are unchanged.
A final CIM PID/creation-time snapshot, with exact native start-tick verification
for potential matches, found zero live owners among 85 saved process receipts.
