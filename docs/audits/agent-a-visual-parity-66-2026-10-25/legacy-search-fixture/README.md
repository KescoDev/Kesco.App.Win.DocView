# Search diagnostic fixture — compile-only handoff

This runs the real, unchanged, binary-pinned `XmlSearchForm()` constructor and Load, with empty XML. It is a **DIAGNOSTIC_BINARY_FORM_FIXTURE**, not normal application startup and not proof that the restored source produced that binary. No constructor/InitializeComponent bypass and no Search/Save/catalog invocation are implemented.

Latest build and exact pins: `../legacy-search-fixture-build-v4-2026-10-26.json`. Earlier build receipts are history. The v4 executable has not been run by this source/build pass. Root coordinates desktop availability and must use the owned supervisor, not run the executable directly:

```powershell
pwsh -NoProfile -File '<v4 build directory>\Run-LegacySearchFixture.ps1' `
  -FixtureExecutable '<v4 build directory>\LegacySearchFixture.exe' `
  -LegacyExecutable 'C:\Dev\StandRecovery-2026-10-25\legacy-reference\Kesco.App.Win.DocView\bin\Debug\DocView.exe' `
  -OutputDirectory '<fresh absolute QA receipt directory>'
```

The supervisor bounds only its newly created process/tree to90 seconds. The UI timer's60-second Cancel close cannot independently bound a blocked constructor/Load; timeout is an incomplete diagnostic, never baseline acceptance. During the coordinated capture, do not invoke Search, Save, SaveAs, option/catalog editors or other actions. The fixture itself invokes none.

Before legacy load, the executable checks the fixed original EXE SHA and every one of46 dependency/config files against the SHA-bound inventory. Its exact original embedded manifest was extracted as resource data without executing the binary. The compiled fixture carries that manifest and matches the inspected source's explicit SetProcessDPIAware and absence of EnableVisualStyles. Its startup framework target matches the original configuration's v4.7.2; original connection/mail configuration is not copied. Explicit ru-RU and an initially empty QA layout profile are fixture deviations. Physical100%/150% runtime evidence remains absent.

Options.Root hardcodes `Software\Kesco`; Load creates/saves default values. The fixture therefore creates a fresh own `HKCU\Software\DocView.QA\A66\<GUID>` and redirects HKCU **inside this process** before any legacy assembly load. It does not copy original HKCU settings, alter ACL/HKLM/database settings or inherit already-open legacy key handles. Legacy close/Dispose/settings writes complete under the redirect. The mapping and its owned handle remain installed through CLR shutdown; only process termination ends them, so late finalizers cannot regain the original profile. The own QA subtree is retained and recorded, not recursively cleaned. API semantics: [Microsoft RegOverridePredefKey](https://learn.microsoft.com/en-us/windows/win32/api/winreg/nf-winreg-regoverridepredefkey).

Every FirstChance exception after arming, including internally caught failures, ends the process with78 before the throwing path can continue into its logger. It records only type/HResult/stack locally. A benign runtime exception can therefore also stop the diagnostic; it must not be reclassified as baseline success. No generic suppression or mail configuration enablement exists. This is fail-fast instrumentation, not a network/SQL sandbox or proof of arbitrary binary side-effect freedom.

Actual ctor/Load source safety and semantic control mappings are separately recorded in `../search-safe-fixture-source-contract.json`. Normal application baseline, effective source-to-binary identity, child condition dialogs, action semantics and physical DPI comparisons require their own evidence.

## 27 October measurement/state extension

The current source adds public read-only metrics immediately after the genuine constructor, at HandleCreated,
after the constructor-registered Load handlers, and at Shown. It records legacy AutoScale/AutoScaleBaseSize,
modern dimensions, font metrics and named control geometry. It never forces a handle or calls scaling/layout.
The original constructor, config, manifest, private-profile lifetime and fail-fast/deadline gates are unchanged.

Both this helper and the WPF Search fixture accept only `DOCVIEW_QA_SEARCH_STATE=Empty|Filled|LongTitle`.
Unset means Empty and uses the unchanged parameterless legacy constructor. Filled/LongTitle use the real
`XmlSearchForm(string, EnabledFeatures.All)` constructor with fixed authored XML: one `КодДокумента` value `666001`, no `open`
attribute and a synthetic title. Arbitrary XML is not accepted. This value is a formatting fixture, not a real
document lookup or permission to execute Search/Save. Root owns all GUI execution and the process-local
environment choice; remove/restore the environment variable after each owned process launch.

The inspected formatter call graph is `SearchOptionsDialog.html_refresh -> SearchOptionsHandler.GetHTML ->
КодДокумента : ListOption.GetHTML -> GetValues(false)/SearchOption.GetItemText`. The last method returns its
input key; constructors retrieve resource strings. No document-description or database lookup appears in
this selected option's formatting path. Source/binary equivalence remains UNKNOWN and FirstChance failure
remains a failed diagnostic. Later build receipts supersede the old compile-only v4 handoff above; actual
100/150 diagnostic screenshots from 26 October are preserved separately, not reclassified as normal entry.

The v7 feature-profile correction retains Empty's historical parameterless constructor. Filled/LongTitle
use the genuine public XML-plus-All overload to match normal `MainFormDialog.On_Search`. The earlier
string-only constructor omitted ShowCheckBoxes and gave a taller summary area; its old Filled capture
remains evidence for wording/font/link roles, not a current normal-search geometry baseline. No source,
binary, profile state or control fields are patched, and no new runtime parity is implied by this correction.
