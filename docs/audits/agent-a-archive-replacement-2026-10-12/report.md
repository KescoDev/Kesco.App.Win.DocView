# Agent A — archive replacement47, 12.10.2026

Status: **DECISION_REQUIRED / native replacement incomplete**. Exact source/tree,
safe build/test evidence and outcomes are pinned in report.json. The source
decision is [decision.md](../../features/archive-replacement-47/decision.md).

| Path | Available implementation/evidence | Unfinished |
| --- | --- | --- |
| Existing edited image replacement | Original RPC/file/cleanup ordering analysed; existing dispatch refusal retains ProvenNoEffects before mutation. Draft/artifact/journal retention regressions preserved. | Actual replacement remains refused; native atomic/CAS guarantee is not available from original contract. Needs explicit ADR choice and corresponding implementation/native fixture proof. |
| Existing printed-form replacement | Original procedure's old-image set/removal and metadata-before-file ordering documented; no copy presented as replacement. | Matching existing form remains refused; same ADR guarantee gap and native matrix open. |
| Split remainder updating source | Existing independent ownership/review/journal and DPAPI retention maintained; confirmed first operation is not repeated. UI explains that archived source remains unchanged when native second operation is unavailable. | Prepared-remainder native replacement still refused; second-operation implementation/restart/Unknown native proof open. |

The native procedure commits SQL metadata before master.sp_CreateDocImage; no
expected revision argument covers client fresh read through file replacement.
An independent legacy writer can act in that gap. File/COM errors or lost replies
may follow metadata effects. Neither a new outer transaction nor a simulated CAS
proves the required original native guarantee. No new SQL/schema/column writes,
permission changes, automatic retries or simulator production fallback introduced.

Recommendation recorded for coordinator review: explicitly amend ADR0007 to
accept original legacy-compatible replacement with its documented concurrent
writer/partial-effect limits, then implement exactly that contract. This report
does not imply approval or enable replacement from a UI confirmation callback.
If that choice is rejected, the existing guarantee must remain an explicit blocker.

Independent physical PDF preparation/staging and safe new-document/new-rendition/
copy/retention regressions were run; those successes do not close any of these
three native replacement gates. No 119/37315 or other user targets were mutated.
An owned disposable native write/reopen fixture remains a separate external gate.

Protected DocumentEditingHostService source and user untracked files untouched;
image/fidelity code owned by B unchanged. No merge with B/integration/main.
Only this own A branch is published, with honest partial status rather than a
claim that three new refusal messages constitute a finished replacement feature.
