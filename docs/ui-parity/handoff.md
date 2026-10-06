# B-UI-01 handoff — completed ready subset, awaiting review

Branch: `codex/agent-b-legacy-ui`. Exact baseline:
`b2932ba0212052392787758ba763191a73214175`; accepted source checkpoint:
`0e0ffd32f6b63f23e505dedcd62bccdb3afbdf64`.
Final source SHA: **`976f1dec2f5eace40e61d2755d120c4560778dd7`**,
including application implementation commit
`95b0229df60b9c95bd485a2158e3b3f10759d63e`.
The following commit containing this report is metadata only; these SHAs identify
the exact reviewed implementation/tool snapshot, not a self-referential report tip.
Commits remain local under the user's supplied no-push rule.

## Delivered

Complete inventory: **65 actual Window classes, 126 total records**, including
variants, embedded surfaces, owner menus/popups and OS dialogs; legacy class,
Designer/resx, inherited/runtime interpretation, source/client geometry,
functional scope/SHA, ownership and separate visual readiness/review status.
42 inspected variant rows spanning 30 primary classes are REVIEW;12 secondary
variants remain READY_FOR_VISUAL. There are65 A_OWNED records, two blocked
reference rows and five waiting-completion rows (five withheld primary classes).
All source comparisons are SOURCE_REFERENCE_ONLY; no matched legacy runtime or
percentage acceptance is claimed.

Ten assigned existing view files changed visually: CatalogPreferences,
CurrentOrganization, PrintedFormPicker, FolderName, FolderDelete, FolderRules,
FolderRuleEditor, FolderRuleApply, SharedFolderAccess, SourceSearch. One new
explicitly invoked LegacyParityVisuals helper supplies local typography/background
and caption wrapping. Two new tools inventory windows and test owned minimum
layouts/native keyboard through the unchanged finite supervisor.

Source client proportions, group order and compact actions are restored. Rule
name is below conditions/explanation while original logical Tab traversal and
busy/chooser disabling remain intact. Printed-form scopes wrap at minimum width;
search captions wrap while retaining bindings and virtualized lists. Existing
commands, handlers, validation, IDs, default/cancel policy, async ownership,
permissions, bounded paging and data access are retained.

Unchanged source-shaped completed Catalog/Type/Storage/Search editor/query forms
were inspected; exact reviewed variants are the REVIEW rows and named artifacts
in the manifest. Secondary unrendered variants remain pending. Neither readiness
nor review means coordinator acceptance of all 35 assigned primary classes.

## Evidence and checks

[Source map](legacy-reference-map.md), [visual differences](visual-comparison.md),
[validation](validation.md), [inventory](window-inventory.csv),
[inspected evidence](evidence-manifest.csv), [source fingerprints](source-fingerprints.csv)
and [remaining ownership](functional-blockers-for-a.md) are the review package.
Sanitized [GUI receipts](run-manifest.csv), [layout runs](layout-run-manifest.csv)
and [regression receipts](regression-manifest.csv) retain success, failure and
excluded-run identities without copying raw logs.
Raw evidence remains private under the temp directory `docview-b-ui-01-20261006`.
SHA256 plus relative paths make artifacts locatable without committing private
rendered content. Before SharedAccess is specifically the intermediate run in
which that view was still baseline; it is not a whole-application baseline claim.

Focused format/verify and final Release build pass; **214 existing regressions
pass**. All eleven existing relevant GUI scenarios have successful evidence,
with final rule and shared repeats; the intermittent full-batch SharedAccess
menu failure is retained. Final layout tool passes six groups and exits normally;
twelve current screenshots were actually inspected. Concurrent evidence was
excluded and repeated sequentially. Native DPI100% is observed;125/150/200% are
blocked. See validation for run/source identity and historical failures.

## Remaining

FoundSearchWindow compatibility view, generic Lookup, shared-membership properties,
separate SearchQueryReview and standalone FolderMove have named missing functional
or reference contracts. None was cosmetically disguised as complete. Preserve
DIV-060 restricted disclosure; do not copy unrestricted source grants.
Several secondary variants, equivalent legacy runtime and higher native DPI need
separate review/setup. WPF control/frame rendering, mandatory safety/status
regions, textual rights, bounded source-folder list and typed rule fields are
documented differences, not asserted pixel parity.

SharedFolders command readiness intermittently fails before the grant dialog;
A should investigate BUI-F06. No MainWindow, Core, Domain, Application,
Infrastructure, Persistence, editor/save/browser, shared tests/tools, project
or common resource file is changed. No new dependency, SQL pattern or DIV.
Preserved untracked legacy experiment build residue is excluded from commits.
Next step is coordinator review and transfer of another finished form batch;
B does not enter A's new UI or the preserved B14/browser experiment.
