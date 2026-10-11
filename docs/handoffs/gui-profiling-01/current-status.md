# Agent B — current revision44 handoff

Status: **TARGETED_AND_CORE_PASS_FULL_FAILED_HANDOFF**. Verification handoff is complete; overall acceptance is **false**, merge recommendation **CHANGES_REQUIRED**. [Final report](revision44-final.md), [machine-readable exact pins/results](current-status.json).

- Actual Page/Thumbnail output menus, Selected/All, empty-selection and stale-revision guards verified. Eight disabled old-scope checks use actual exact-source WPF with simulated ports; published-main scope closure is recorded separately. Both backend output pilots pass.
- Four published preview/editor physical PDF pilots pass after A's Escape fix.
- CoreGui: **3/3 Managed + 3/3 Native PASS**, arithmetic means **88547.854533 / 88555.020200 ms** on product **6f7dde07**, final runner **2ab25ddd**.
- Full Managed: one complete comparable attempt, **270 PASS / 7 ERROR / 3 TIMEOUT**, **718477.8771 ms**. No successful Full mean. Further long repetitions stopped.
- Confirmed product observation: TIFF119 export fails with **Unsupported / SourceAcquire**, zero PDF, reproduced independently on Native. A/coordinator owns product correction. Other Full failures distinguish strict cross-format pixel oracle and physical subsequent/reverse input ambiguity; two short Native physical probes pass without erasing the original failures.
- Independent displayed PDF/Wang/atomic-output and accepted three-run Full matrix remain open. Real-domain network/mail/equipment/DPI acceptance remains USER_DEFERRED.

Self-contained domain automation ZIP: `C:\docView_migration\artifacts\AgentB-GuiProfile\Revision44\DocView-GuiProfile-Automation-bfba8be31a3443c2a39df41ee4f16a74.zip`; SHA256 `AA0E3D52F91EB9088B6639BEF48049AF19E8D2A0E75B5313BC719C2EC0B752FE`. [Runbook](../../../tools/validation/gui-profiling-01/README.md).

All owned processes have exited; cleanup postmortems leave zero unverified processes. The Full attempt's one initially unverified receipt is preserved alongside its later verified absence. **STAND_RELEASED** refers only to these owned invocations; there is no shared stand lock.

Historical reports retain their original pins and failures: [revision43](final-revision43.md), [initial revision44 pilots](revision44-targeted-results.md), [stale-scope resolution](revision44-stale-scope-resolution.md). They do not supersede this index. Protected user source and untracked experiments remain untouched; main/integration are unchanged.
