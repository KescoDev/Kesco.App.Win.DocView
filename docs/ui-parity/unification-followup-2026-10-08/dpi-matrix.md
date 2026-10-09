# Native DPI matrix

| Scale | Expected DPI | Result |
| --- | --- | --- |
| 100% | 96 | Executed. Owned HWND measurement; awareness 1 (system aware); work area 2560 × 1392. Per-window dimensions in capture-index.csv. |
| 125% | 120 | BLOCKED_ENV. Explicit probe rejected actual 96. |
| 150% | 144 | BLOCKED_ENV. No corresponding own native display context was available. |
| 200% | 192 | BLOCKED_ENV. No corresponding own native display context was available. |

Gate receipt: `%TEMP%\DocView-UiUnify-search-52c797caeccf43c3a6415246719106ce\dpi-blocked.json`.

After entering an appropriate own RDP/display context, run:

```powershell
tools/validation/ui-unification/Invoke-VisualProof.ps1 -Mode panes -ExpectedDpi 120 -VerifyNames
tools/validation/ui-unification/Invoke-VisualProof.ps1 -Mode folders -ExpectedDpi 144 -VerifyNames
tools/validation/ui-unification/Invoke-VisualProof.ps1 -Mode features-keyboard -ExpectedDpi 192 -VerifyNames
```

Repeat the relevant modes for each native scale. The same gate applies to all modes; it cannot silently turn a mismatched DPI into a pass. Existing raster125/150/200 images are supplementary only and not used as native acceptance.
