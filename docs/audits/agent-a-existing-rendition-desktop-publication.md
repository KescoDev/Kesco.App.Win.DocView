# A-DEV-02 — exact report/source commits

Own branch: `codex/agent-a-development`.
Coordinator assignment base: `d1ad40799a12cb537c79eb1853199a33c249f3cc`.
Initial implementation: `246ffdec6131369fec010aafe6b2c6dc173b2d7b`.
Final implementation/tool/test source and tested SHA:
`940fe52f86d5b46705ae0e27c63beba326122d34`.
**Report SHA: `057dc44b7a2b91c69a12b28aca9206b49403b0ec`.**

The report commit changes only documentation:
[handoff](agent-a-existing-rendition-desktop-handoff.md),
[validation](../features/agent-a-existing-rendition-desktop-validation.md),
progress/inventory/README and rendition tool README. This subsequent record
also changes only documentation; tested runtime/test/tool source is unchanged.
Neither commit imports B work or expands its whitelist.

During publication, ordinary push was rejected because coordinator
documentation arrived concurrently: `00c7873f7d29a7822c5a551111cfc3568bc96ebd`,
`8872ef428f523749c4e3037a14fd1c73f49c4ad4`,
`e7efeb90d182f371d031eeb9effe0c5b68634ae2`, then
`da4d89897624817b8536126da093d0841fd1c273` (B screenshot evidence disposition).
These changes were read and preserved
by ordinary merges; no force/history rewrite. They clarify larger development
stages and risk-based validation, not a new functional assignment. Already
successful runs are retained with original tested SHA; no runtime run is repeated
for these docs-only updates. The report's original 14-case matrix had already
completed before the clarification was received.

Known validation durations: full suite 776.16 s, discovery 3.51 s, preliminary
focused runs 22.41/228.49/27.87 s. The excluded stale-binary run took 20.51 s.
These are recorded process times, not estimates of total development/GUI time;
no reliable aggregate coding-time measurement is available.

Full SQL/save opt-in: 2135/2135, no failures/skips, normal native exit 0.
Discovery: 2109 definitions/distinct TRX IDs + 26 deferred cases = 2135.
One complete local/UNC GUI matrix: 14/14, actual root/worker exits.
Stand released 2026-10-06 17:48:11 UTC. Evidence and named limitations are in
the report above; B13/production/visual parity are not declared complete.

After ordinary push, confirm own remote HEAD equals local publication HEAD;
keep that exact result and push timestamp in private evidence. Poll this branch
at five-minute intervals only after the report has been pushed. A new coordinator
assignment suspends polling until that assignment is completed and its report
is pushed. Do not start B14/browser or alter coordinator state independently.
