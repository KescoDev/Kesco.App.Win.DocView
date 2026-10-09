# B1 checkpoint — actual post-save ownership and routes

Task B-NATIVE-FORMS-07 remains ACTIVE; this is a finished B1 checkpoint, not closure of B2–B8 or domain acceptance.

The committed IDs are captured in `CommittedSaveFormHandoff`. `CommittedSaveFormResult` separates ownership registration, actual route acceptance, and server-persisted form selection. Main joins the workflow's actual initialization; the workflow joins the browser's Loaded notification. Repeated requests reauthorize the original route without replacing an unchanged browser. Late helper failure is delivered to the committed-save owner and closes/drains its child. Optional failure never repeats Save or alters its receipt.

Reused captured DocumentWindow refreshes the actual controller/details and catalog before selecting electronic data. Removed forms and revoked authority clear stale state; the normal preview transition guard remains in use. No shared A files or transport implementations were changed.

Validation: 50 focused portable tests passed, 0 failed/skipped (`b1-tests.xml`). Actual Main/Form/DocumentWindow WPF proof with original private browser stdio, job and child HWND: `b1-owned-wpf-proof.json`. The controlled helper acknowledges a synthetic page; it does not prove HTML/production-server rendering. No SQL writes, external sends, printer calls or Save replay occurred. Supervisor proves own lifetimes exited and unique Local mutex returned (`b1-supervisor.json`): STAND_RELEASED.

The first actual fault injection exposed lost late transport-exit notification (`b1-first-native-exit-failure.json`). The shared transport abort cancels its state queue; the eform-owned display now independently observes its attached native lifetime. Subsequent proof passed. Initial proof-only compilation required an Expression alias and correction of an inconsistent synthetic property date. Final source validation will be pinned in the package report after all phases.

Live server form persistence, real HTML renderer and test-domain acceptance remain USER_DEFERRED. That limitation does not replace the remaining independent native mutation/producer work.
