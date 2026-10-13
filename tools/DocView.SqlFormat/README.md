# SQL formatting

The project uses [Laan.Sql.Formatter 0.3.5](https://www.nuget.org/packages/Laan.Sql.Formatter/0.3.5) and the existing project version of Microsoft SQL Server ScriptDom (180.117.0). NuGet restore installs both automatically.

Project settings are in [.sqlformat.json](../../.sqlformat.json): four spaces, 120 columns, one column per line, and blank lines between clauses. The file is copied to application/tool output and publish output. Runtime loads this explicit file once; it does not search the working directory or user home. Restart after changing settings. Missing/invalid settings use the project defaults.

Run from the repository root:

```powershell
dotnet run --project tools/DocView.SqlFormat -c Release -- --write .
dotnet run --project tools/DocView.SqlFormat -c Release -- .
```

The second command checks formatting and exits with 1 when changes are needed. Inventory is restricted to Git-tracked C# and SQL files under src/tests/tools. Roslyn locates constant and interpolated C# expressions; ScriptDom identifies SQL. Protected DocumentEditingHostService.cs and user untracked files are excluded before reading. There is no Regex-based SQL or C# rewriting.

Laan formats supported batches. ScriptDom verifies token identities, exact identifier/literal spelling and adjacent operator tokens; unsupported Laan grammar uses layout of the original lexical tokens. If safe output cannot be established, the original text remains. C# raw-string conversion is checked by parsing the generated expression and comparing SQL tokens, interpolation expressions and concatenation boundaries. Existing SQL literal spelling and content are retained, including comments, Unicode and embedded line breaks.

The execution boundary formats text commands **before sending them to SQL Server**, including Dapper's final expanded IN parameters. ADO.NET text nonqueries and stamp scalar/transaction commands use the same formatter. Command observations capture the actual bound command text. SQL Server Profiler therefore receives the multiline text batch/sp_executesql statement, rather than merely a formatted client log. StoredProcedure RPC names and parameter values/types/directions are unchanged; the server owns rendering of RPC envelopes and stored procedure definitions.

A bounded process-local memoization cache holds at most 256 entries / 524288 characters across keys and values. It contains formatted text, not query results. It does not affect database reads, permissions, transactions, cancellation, SQL120 or page/image caches.

Finite build/test/source checks with an invocation-local mutex and owned process cleanup:

```powershell
$evidence = Join-Path $env:TEMP ('docview-sql-format-' + [guid]::NewGuid().ToString('N'))
./tools/DocView.SqlFormat/Invoke-Checks.ps1 -Mode Tests -ArtifactDirectory $evidence
```

Mode Build builds WPF without publication; Mode Source checks the source inventory. Tests select SQL adapter/contract, formatting, parameter, budget and diagnostics regressions without SQL stand writes. No GUI or Profiler session is launched by these commands.
