# Native publication and default logging —12.10.2026

User-requested branch: codex/rewrite. Product commit7bec2b23 honors
DisableAnonymization=true for bounded local SQL/text/connection/parameter/exception
values; false explicitly restores protected logging. Export/email/console settings
retain independent protected projections. Default directory is executable/logs;
CLI/env directory overrides remain authoritative. DIV171 records the user decision.

Native-only publication: all four own application hosts are single-file, one private
.NET10 runtime shared by the components. Native CEF DLL/resources remain physical.
DeploymentProbe is excluded. Exact source/tree/path/archive hashes: report.json.

Validation:111 focused tests PASS/0 SKIP;32 actual isolated published-GUI checks PASS;
10 actual published-worker TIFF/PDF inspection/render/preparation/owned-cleanup
checks PASS. All three subprocesses load packaged coreclr with global runtime env
pointing to a missing directory and PATH restricted to System32, then exit normally.
Browser proof covers startup/owner EOF, not real navigation. Package manifest passes;
logs exists and no dated directory appears beside the executable. Final owned jobs
have normal whole-tree drain, no forced cleanup and Local mutex returned.

The initial stale GUI helper and component harness mistakes are retained as negative
stand evidence and corrected before the final successful runs. Synthetic fixtures
remain unchanged. No SQL/schema/registry/device mutations, foreign cleanup, Full
benchmark or new production acceptance is inferred. Previous publications remain
available; the report identifies the exact new package.