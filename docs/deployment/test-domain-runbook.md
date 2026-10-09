# First test-domain launch — B19/B20

Execute under the intended ordinary Windows operator in an existing approved test
domain. This is a preparation runbook; actual deployment requires the inputs in
[test-domain-inputs](test-domain-inputs.md). Keep all evidence private. B20 remains
open over mandatory business, SQL2008R2, ordinary-rights and external gates.

Each database receives its own full legacy value: `DS_user`, `DS_doc`, `DS_person`,
and optional `DS_buh`. Each exact key is read from the current operator's
`HKCU\SOFTWARE\Kesco`, then from the same process environment variable only when
that registry value is absent. Empty/invalid/access failure never triggers fallback.
Server, catalogue, authentication and TLS are specified independently inside each
value; there is no localhost/default-catalog or cross-role substitution.
Configure using the placeholder-only example outside Git, then launch:

```powershell
. '<private reviewed configuration>\test-domain-config.ps1'
& .\DocView.exe
```

Use the intended domain operator, with existing SID mapping and database access.
Authentication and explicit TLS options remain those supplied in each approved DS_*.
By direct user instruction, absent TrustServerCertificate defaults to true; an
explicit false is respected. REG_SZ and REG_EXPAND_SZ are supported, with standard
registry expansion and no registry rewrite. Credentials are not
bundled. Missing DS_buh disables only the optional accounting integration.
Approved web origins are supplied separately by `DOCVIEW_WEB_ALLOWED_ORIGINS`.
Both publication modes include their runtime and need neither SDK nor an installed
.NET10 runtime: `-SharedRuntime` uses one private runtime; omitting it publishes
independent self-contained main/helpers. Keep the entire distribution together.

The previous bb2640f/4fdb22f packages are sealed historical artifacts and predate
DB-CONNECTIONS-SOURCE-02/LOG-SQL-NOTIFY-01. They are not relabelled as compliant.
Further publication is USER_DEFERRED. Obtain a newly reviewed exact integrated
package before using this updated domain runbook. A-RUNTIME-SETTINGS-07 implements
role routing/executor diagnostic publication and shared notification composition;
the coordinator must review and integrate its exact handoff with B's native work.
Current Release/source checks are not a new deployment or clean-machine check.

1. Obtain the reviewed ZIP SHA256 and manifest SHA256 from the coordinator's exact
   handoff. Choose a **new** local binary directory with ordinary read/execute
   rights. Retain the previous package, original display profile and documents.
   Do not install SDK/.NET, drivers, services or change accounts/ACL/firewall/DB.
2. Restore with Windows PowerShell 5.1; trusted values below are placeholders.

   ```powershell
   & '<reviewed-tools>\Restore-DocViewPackage.ps1' `
       -Zip '<candidate.zip>' -ExpectedSha256 '<trusted ZIP SHA256>' `
       -Destination '<new local folder>\DocView тест'
   ```

   Verification refuses overwritten binaries, path traversal, missing/extra/hash
   mismatches and reparse directories. If interrupted, leave that new partial
   folder for diagnosis and choose another new directory; old package is intact.
3. Copy/edit `deployment\test-domain-config.example.ps1` outside the package using
   the approved test SQL/HTTPS inputs. Dot-source in the operator launch shell.
   It changes process environment only. Leave FullPageCache OFF and print, UDC,
   WIA and EWS disabled. Never store passwords/connection strings/cookies in JSON.
   With unchanged `appsettings.json`, strict manifest verification remains enabled.
   An explicit config edit needs `-AllowConfigurationOverride`; that exception
   covers only root appsettings, and its safe defaults/no-secret checks still run.
4. Run the packaged preflight from an unrelated cwd, without SDK or global .NET.

   ```powershell
   $package = '<new local folder>\DocView тест'
   $result = & "$package\deployment\Test-DocViewDomainPreflight.ps1" `
       -PackageDirectory $package -ExpectedManifestSha256 '<trusted manifest SHA256>' `
       -ProbeSql -ArchiveReadFiles @('<approved TIFF read fixture>', '<approved PDF read fixture>')
   if (-not $result.Success) { throw 'Preflight failed; inspect private safe receipt' }
   ```

   Omitting SQL/archive flags checks package/config/runtime only (`PACKAGE_ONLY_OK`).
   Current preflight reports key/source only and resolves DS_* through the same
   read-only resolver. Required startup roles are DS_user/DS_doc. Documents metadata
   uses DS_doc; operator SID mapping is read through DS_user. Configured DS_person
   gets an independent optional SELECT1 check; its result never implies native fax
   recipient acceptance. DS_buh provenance is reported but it is never connected.
   There is no alias/cross-role fallback. These metadata reads do **not** invoke product
   TestConnection/GetIP, sp_Настройки, replication/read markers or any native save.
   Archives are opened FileAccess.Read without content logging. Identity-owned job
   deadline is 25s plus finite pipe/cleanup deadlines; `invocation-release.json`
   must show returned mutex and zero owned descendants. Success is not SQL2008R2,
   product workstation-contract or ordinary-rights acceptance.
5. Launch `DocView.exe` with the same approved process environment
   and private `--log-directory`, from an unrelated cwd. Keep Runtime, helpers,
   CEF assets/locales, settings and licenses together. Product startup is a separate
   integration phase: its original TestConnection/settings behavior can have server
   effects, so it is **not** called read-only preflight. Use approved fixtures.
6. Check read navigation, TIFF/PDF full page and thumbnails, owned secondary-window
   close, keyboard focus, RU/EN/ET, detached Cancel and settings persistence. Do not
   infer real domain/paired DPI/legacy parity from the developer VM. Image editing,
   read marking or language/settings Apply are writes and require the matching
   dedicated fixture/operator scope. Record source/package SHA and first failures.
7. Run native save/replace/recovery, rights revoke/coexistence, web sessions,
   scanner/print/fax/mail **later**, separately, with specified fixture targets,
   authorized recipients/devices and rollback owner. No simulator fallback.
8. Close only this invocation's windows/processes; verify owned shutdown. Rollback
   switches the launch path to the retained previous binary folder. It does not
   reverse DB/document effects. New optional Version1 placement remains compatible;
   unreadable/future profiles are preserved, not silently overwritten. Restore a
   settings backup only explicitly, after stopping its owning application.

Diagnosis uses stable outcome codes and private logs; never paste credentials,
connection strings, document content, raw provider errors or SID into Git. Keep
the failed new package untouched for hashes. Missing dependency/SQL/SMB is a
specific failed check, not permission to reinstall or change server behavior.
