# Questions for integration (not accepted DIVs)

Do not modify the shared DIV registry from this branch. These candidates do not
authorize new behavior; integration gates below remain closed.

| Candidate | Source behavior / problem | Recommendation / impact | Gate |
| --- | --- | --- | --- |
| Direct Disk/Email fragment | Send dialog disables crop; ImageModel copy and Print have fragment support. A portable crop does not prove that Email/Disk offers that direct command. | Integrator should document a B14 direct fragment command with capture and geometry mapping if wanted. No SQL changes justified. Existing graph crop remains valid metadata. | Direct Disk/Email fragment selection returns UnsupportedCapability until accepted DIV/wiring. |
| Unsafe custom filename | BuildFileToSendName uses nonempty custom verbatim; only automatic name repaired with OS invalid chars. Path.Combine could interpret separators/root. | Platform adapter should validate names and ask for a new name without altering raw input. This slice only guards logical path strings and returns review; no automatic repair or OS validity claim. No DB effects. | File publication needs concrete OS validation; invalid custom never releases through a plan. |
| Archive audit timing/receipt | Disk, Email, Print log before release; failures can leave logged attempts without output. Moving logging after release changes server workflow. | Preserve existing pre-release gate/columns/procedures; distinguish attempt from actual completion in client receipt. Any new server effect needs separate explicit instruction. | No audit/receipt/transport implemented; integration must prove existing SQL effects. |
| Print layer filtering | Print respects group/view checkbox, fit/orientation/copies/area; generic editor annotation policies cannot capture that. | Future B16 neutral print contract must capture these exact facts and authorize independently. No assumption that PDF output equals print output. | Builder returns PrintContractRequired even if supplied capability claims Print support. Rights and fragment shape are represented now; no print plan/runtime capability is claimed. |
| Saved output parameters | UseParametersToSave=false, hydration false, list population commented; DALC exists but is inactive. | Keep disabled unless integrator explicitly restores the source workflow after full SQL/write-target review. No extra audit columns or settings writes. | Planning has no preference persistence or automatic send-after-save. |
| Empty Email attachments | Legacy prompts and may send body-only; document output task requires nonempty plan. | Treat body-only email as a separate B15 mail request, not a successful empty document-output plan. No change to mail transport here. | Empty OutputSelection never creates OutputPlan. |
| Freshness evidence | Rights holder caches; legacy has no uniform last-moment revoke receipt/version token. | Future provider re-read existing authorization/source facts before actual release as assigned by B14; local owner invalidates client version. Client GUID is no DB concurrency token. | Plan never authorizes release; no new SQL/CAS workflow invented. |

Legacy invalid-input handling is not a license for silent truncation/repair.
Bounds and typed refusal are portable contract guards, not changed server behavior.
