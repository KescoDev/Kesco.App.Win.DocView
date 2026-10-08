# A completion focused validation

Run independently in A's checkout/RDP session under the local guard; no B handoff is required. These checks do not replace native B13/B14 integration or external service acceptance. Preserve first failures outside Git. Never launch stale binaries after a failed build.

1. Confirm unchanged Guard438ee53 and admission in the current session. Full-page cache defaults OFF; no schema/column scan, DDL, production recipient or phone number.
2. Run scoped `dotnet format` and verify with `--no-restore --include` restricted to changed A-owned C# paths. Product and test project compilation can be shared, but only the selected feature test namespaces execute.
3. Build and run these targeted tests sequentially:

```powershell
dotnet build tests/DocView.Tests/DocView.Tests.csproj -c Release -v minimal -m:1 -nr:false
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~DocView.Tests.SqlClientWorkstationTests|FullyQualifiedName~DocView.Tests.Mail.|FullyQualifiedName~DocView.Tests.Printing.|FullyQualifiedName~DocView.Tests.Acquisition.|FullyQualifiedName~DocView.Tests.Fax.' --logger trx --results-directory $evidence --blame-hang --blame-hang-timeout 90s
dotnet build tools/validation/b15-b18/GuiProof/DocView.B15B18.GuiProof.csproj -c Release -p:DocViewSkipPublishedWorkers=true -v minimal -m:1 -nr:false
dotnet build tools/validation/b15-b18/Supervisor/DocView.B15B18.Supervisor.csproj -c Release -v minimal -m:1 -nr:false
dotnet build tools/validation/completion-a-2026-10-08/IncomingHost/DocView.Completion.IncomingHost.csproj -c Release -v minimal -m:1 -nr:false
```

`$evidence` must be a new private TEMP directory for this attempt. The filter includes existing directly affected feature regressions, not the full suite. A successful compile is not native runtime proof.

4. Run the existing guarded `tools/validation/b15-b18/Invoke-DocViewB15B18Proof.ps1` twice with separate fresh `-ArtifactDirectory` paths: first `-CompletionNative`, then `-ReviewFixes`. The first uses the real isolated XPS writer with synthetic colored pixels, reopens/rasterizes XPS and checks page order, Auto orientation, fit whitespace, actual supplied driver DPI and UI preview invalidation. It never submits a spooler job. The second is the existing affected incoming/print/fax lifecycle matrix. Both have the unchanged independent finite supervisor and Guard admission/release proof; forced cleanup cannot become PASS.
5. IncomingHost is a dedicated async console entry for the actual UNC worker. Use only an explicitly authorized synthetic share/root. Validate original hashes, captured FileStream contents, readiness/replacement, cancellation and owned child exit; do not create shares, change ACL/firewall or probe production roots to obtain a PASS. Local-only provider tests do not establish UNC runtime.

All new EWS contract tests use an in-process HTTP handler for `example.invalid`: they serialize the actual requests and exercise the real adapter but do not make an external request. EWS Windows authentication, server-specific query behavior and authorized recipient smoke remain separate gates. Native fax tests capture the exact RPC through a fake DataAccess executor and never call telephony.

Final report must identify source/tree and actual commands, first failures, binary/tool hashes, normal/forced exits and cleanup. At the end of every local run, including failed checks, explicitly return A's acquired guard in `finally`; do not retain it while writing reports. Verify owned processes have exited and record the session ID and local release evidence. A failed test may still release its guard; unproved process cleanup must be reported explicitly. No cross-session slot or STAND_RELEASED handshake exists. Never release another agent's guard or terminate their processes. Use distinct owned fixtures and TEMP roots.
