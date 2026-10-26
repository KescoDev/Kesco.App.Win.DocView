# Explicit semantic comparator mappings

`compare.mjs reference actual new-report mapping.json` enables semantic mode.
Without a fourth argument it retains same-view unique-AutomationId smoke mode.
There is no name similarity, case folding, prefix guessing, technical-tree matching
or automatic conversion of source control names into UIA identifiers.

Schema: `semantic-mapping.schema.json`. Each required semantic entry resolves
exactly one node on each side using an AND of exact `AutomationId`, `Name` and/or
`ControlType` strings. Missing, ambiguous, duplicate semantic IDs and reuse of a
node for two semantic entries are failures. Duplicate nonempty AutomationIds also
fail the old same-view mode; explicit unique selectors are required instead.

Source-only Search candidate example (not executable):

```json
{
  "SchemaVersion": 1,
  "Purpose": "LegacyWpfRuntimeComparison",
  "Status": "SOURCE_CANDIDATE_NEEDS_RUNTIME_BINDING",
  "Form": "Search",
  "State": "normal",
  "Provenance": {
    "Reference": "legacy source contract path and SHA",
    "Actual": "WPF source path and SHA",
    "Mapping": "Source-derived normal state; runtime selectors unknown",
    "ReviewedBy": "Source review only, NOT runtime binding"
  },
  "Elements": [{
    "SemanticId": "search.saveAs", "Required": true,
    "ReferenceSource": {"SourceControlName": "bSaveAs", "SourcePath": "legacy source file"},
    "ActualSource": {"AutomationId": "source-known-WPF-id", "SourcePath": "WPF source file"},
    "Reference": null, "Actual": null
  }]
}
```

The comparator refuses `SOURCE_CANDIDATE_NEEDS_RUNTIME_BINDING` before selecting
nodes. Designer `Name`, control field names or source-known WPF IDs alone do not
establish measured runtime identity. Normal/saved-edit mappings must separately
include only their state-applicable actions; do not use fuzzy fallback for missing
buttons.

After actual UIA observation and independent review, set `Status=RUNTIME_CONFIRMED`,
keep `Purpose=LegacyWpfRuntimeComparison`, pin exact lowercase SHA256 of both raw
`passport.json` files in `Provenance.ReferencePassportSha256` and
`ActualPassportSha256`, and populate `Reference`/`Actual`, for example:

```json
{"SemanticId":"search.accept","Required":true,
 "Reference":{"Name":"Найти","ControlType":"Button"},
 "Actual":{"AutomationId":"Search.Accept","ControlType":"Button"}}
```

That example is illustrative, not a confirmed product selector. Runtime mode
rejects authored mock passports and stale passport pins. Both real passports also
need independently confirmed matching physical monitor/session DPI; target-window
DPI cannot supply it. No resampling, implicit scaling or threshold changes occur.

Each mapped region reports pixel changes, boundary deltas in DIP and available
Name/Enabled/ControlType/Offscreen/FontFamily/FontSizeDip/FontWeight facts. Missing
facts remain `UNSUPPORTED_*`; fonts are not inferred from defaults or from UIA's
control type. `MEASURED_DIFFERENT` facts fail diagnostic agreement even if PNGs
happen to match. Common unmapped actionable types are listed for review; their
presence does not demand a one-to-one correspondence of technical UIA trees.

Authored unit test mappings use `Purpose=AuthoredSemanticSmoke` and
`Status=AUTHORED_SEMANTIC_SMOKE`; both input passports must explicitly declare
`MockComparatorInput=true`. Their result has `runtimeComparisonPassed=false` and
cannot prove any legacy baseline. All modes retain `fullVisualAcceptance=false`:
diagnostic pixel/geometry agreement does not establish complete font, behavior,
focus, owner-drawn or state-matrix acceptance.

```powershell
$node="$env:LOCALAPPDATA\DocViewDevTools\node-v24.22.1-win-x64\node.exe"
& $node .\smoke-semantic.mjs C:\Dev\StandRecovery-2026-10-25\semantic-smoke-unique
```

The CLI smoke tests different technical IDs mapping to equal regions, controlled
six-DIP shift, missing/ambiguous selectors, duplicate semantic IDs, unconfirmed
physical DPI, missing provenance, source-candidate refusal, authored→runtime
refusal and independently changed Enabled state. It never launches a desktop app.
