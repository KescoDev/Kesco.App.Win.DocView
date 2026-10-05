# B13-RD — concrete desktop recovery assignment

06.10.2026. Branch `audit/codex-agent-a-remediation`.
Starting SHA `4b34531ad0cca91f56ffaa775cf8d12316d984c6`;
assignment commit `6bd61c7de48f06d979e1e4272bb09ae33aa9fc4d`.
Scope: [coordinator assignment](../tasks/agent-a-b13-recovery-desktop.md).

## Trusted entry and state

The stand root retains one actual `DocumentSaveResult` returned by its owned save
window. A cancelled picker/window without a result does not replace that handle.
Recovery receives this exact result, never a selected document, guessed positive
IDs, directory scan, reconstructed request or arbitrary GUID supplied by a user.
One retained handle and one active root command bound history and child admission.
Opening recovery, checking, reopening runtime and closing do not submit content
or run completion. Operation/backend/known identities/required groups remain
bound to the original result. Mode is displayed only when supplied by an actual
completion review; result IDs alone are not proof of confirmed content.

`DocumentSaveCompletionViewModel` borrows the existing coordinator. Recovery
obtains the exact journal/probe result, then, when the existing stand capability
and confirmed content permit, a readonly completion review. Required/completed
groups come from those observations. Unknown, missing journal/content and
cancelled/failed reads retain the last trusted result, invalidate review/approval
and explain reconciliation rather than claiming nothing was saved. A retained
complete receipt is historical, not a successful current check: the model exposes
HasCurrentResult and the desktop returns no new observation when checking failed
or was cancelled. Root keeps its handle with a historical-status caption. Native
capability remains unavailable for continuation; readonly recovery remains usable.
Every continuation fetches a new review, checks provenance, prompts explicitly,
then uses a fresh AttemptId and the existing approval/CAS protocol. Stale approval,
revoked facts and partial effects are handled by the existing coordinator;
UI does not retry groups, rebuild requests or implement a second save engine.
Complete results disable completion. Repeated clicks join one command.

## Stand restart and injected fault

The explicit `--demo-save-recovery` mode (optionally with `--demo-save-unc`)
uses only the existing standalone runtime. Its captured options retain marked
archive and private catalog/journal/artifact roots across runtime reopening.
An existing `CatalogPublished` fault callback loses one dispatch response after
actual publication. This is an injected simulator fault, not a real outage.
Ordinary/native startup has no fault. The root's exact returned handle survives
same-process runtime reopening; there is no generic process-restart operation
browser or new durable handle store. A new process without an originating trusted
handle has no recovery entry (named gate, no guessing). Reopening first resolves
draft ownership and closes views, then drains runtime and opens the same options;
no reset, cleanup, new-source registration or latest-file search.

## Windows and ownership

`DocumentSaveRecoveryWindow` is modeless, owned by the stand root, with bound
status, actual document/image identities, mode/capability, bounded virtualized
group rows and Check / Complete remaining / Close actions. The completion prompt
is owned by recovery, shows exact fresh groups/identities/mode and typed warnings,
and defaults to Cancel. The prompt also lists the actual type/person IDs, current
link target/direction/field IDs and fax identity for missing groups only; it does
not dump personal labels or raw requisites. Escape, title-close and caller cancellation never approve.
No private paths, requisites, revisions, leases or exception text are displayed.

Root commands serialize save/recovery/reopen with finite owned deadlines.
Completion commands have existing five-minute scopes; prompt has two minutes.
Close cancels commands and joins prompt actual Closed, VM drain and recovery
actual Closed before runtime disposal. The view implements `IOwnedLookupWindow`
and uses `OwnedWindowRequest`. Dependencies remain borrowed by VMs. Refused
draft shutdown retains owners; teardown failures preserve explicit close/reopen
retry without deleting durable evidence. No polling timer or detached child.

## Legacy / boundaries / validation

Legacy references (read-only, CP1251): AddDBDocDialog.cs insert/person writes;
SaveToArchiveComponent.cs success callbacks; SaveFaxComponent.cs association.
Legacy HEAD `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`; Data gitlink
`e04c55a34e04b207020138eadbacd9336fee0159`; Document gitlink
`cde65781b44a50b6abeef150baec2e23688e6cbd`.
This concrete UX implements existing [DIV-132](../legacy-divergences.md), not a
new business divergence or native completion contract. No native checkpoint,
Work/message/link/form/navigation follow-up, source cleanup or new SQL pattern.

Implement logic/composition, then C# WPF visual, then portable/actual-worker tests
and finite supervised local/UNC GUI scenarios. Assert unchanged source hash,
same operation/document/image IDs, one content publication, readonly opening and
restart, cancel-before-effects, fresh approval, missing-groups only and owned
clean shutdown. Actual-worker prefix cases include persons and whole link group
confirmation before a fax remains. A link target is seeded via the existing stand
save before the operation under test; its separate fixture publication is not
miscounted as the original operation's content. Existing stale/revoked/cancellation seams remain authoritative.
Run focused formatting, Release build, related regressions, one unfiltered full
suite with guarded SQL/save opt-ins, plan validator and seven Agent B roots check.
Evidence belongs in the validation/handoff documents; TEMP screenshots/logs/TRX
are not committed. Whole B13 stays InProgress; native/external/SQL2008R2 gates
remain explicit. No projects/packages/coordinator/Agent B files are changed.
