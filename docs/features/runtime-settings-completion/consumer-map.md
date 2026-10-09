# A-RUNTIME-SETTINGS-07 consumer map

Activation: 410b6e241a2a73076e0e2eb3d80287f08039d137 (revision30).
Accepted product d67a844b023218a6bd9d3d7fd74603d61facc746,
tree03bedd15f022cb20de4cea73b64061bd11fa49fb. No moving B ref imported.

| Source | Existing consumer | Integration to complete | Check |
| --- | --- | --- | --- |
| AppEnvironment.LangData / LanguageDALC(ConnectionStringUser) | SqlOperatorLanguageStore | DS_user for language, DS_doc for aggregated settings | Distinct recording executors |
| DocumentEnvironment.EmpData / DALC.EmpDALC(DS_user) | Workspace employees, employee search/name directory | Separate Users executor; keep document guards/queries on Documents | Role routing regression |
| SettingsDALC(ConnectionStringDocument), vwНастройки | Message/Fax/Workflow stores | Actual preferences/admission consumers | Changed fields, cancellation, uncertain reread |
| DocumentEnvironment.PersonData/PersonsUsedData(ConnectionStringDocument) | Document/search persons | Retain DS_doc despite cross-database names | Source/read/write inventory |
| DocumentEnvironment.FaxRecipientData(ConnectionStringPersons) | No equivalent native recipient editor in accepted source | Independent lazy DS_person port; do not invent fax dispatch | Explicit remaining handoff |
| BuhDALC(ConnectionStringAccounting) | Catalog accounting | Lazy DS_buh, no unrelated startup connection | Missing/invalid optional role regression |
| Program / SplashForm cabinet.Image | StartupSplashPresenter | Real entry point first paint/main ready/failure | Actual DocView process |
| All SQL execution boundaries | SqlDatabaseExecutor partials | One borrowed run session, phase/key, retained original outcomes | Controlled provider faults |
| MainForm.LoadMessageFirst | Work/child ordering already exists | Catalog/Found/Shared/DocumentNode ordering + stale phase rejection | Current/stale selection regression |
| MainForm settings/launch consumers | MainWindow, native preference consumers, IPC | Named settings, source callbacks/tray/console/replication | Source-specific controlled checks |

All entries above are implementation targets, not claimed acceptance. SQL statements,
fields, procedures and native save/forms roots remain unchanged. Windows/domain,
SQL2008R2 and actual external endpoints are separate evidence gates.
