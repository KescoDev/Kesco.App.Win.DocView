# Тестовая публикация DocView — Windows x64

## B19/B20 — scoped Release candidate и доменный preflight

`Publish-DocViewStand.ps1` требует clean tracked source и допускает
`-ExpectedSourceCommit <exact SHA>` / `-RuntimeVersion <installed 10.0.patch>`.
Новый каталог, manifest каждого физического файла, adjacent manifest SHA256,
ZIP+SHA256, source/tree/SDK/runtime receipt и CycloneDX SBOM дают проверяемый
комплект. Это не закрывает production/ordinary-rights/SQL2008R2 acceptance.
Один private runtime обслуживает main/imaging/Chromium/opt-in LegacyHost и
read-only DeploymentProbe; imaging native libraries остаются физическими.
Старые комплекты не перезаписываются; secret-safe defaults/cache OFF сохраняются.

Windows PowerShell5.1 инструменты копируются в package/deployment.
[Runbook](deployment/test-domain-runbook.md) содержит restore, trusted hashes,
read-only preflight и последующие отдельные product/integration фазы.
[Входы домена](deployment/test-domain-inputs.md) отмечают REQUIRED/UNVERIFIED,
не подставляют production или админскую учётную запись. Installer/schema hooks,
GetIP/TestConnection, sp_Настройки и отправка в preflight не вызываются.

Текущая публикация не заменяет полную приёмку B20 и не означает production parity.
Legacy/submodules/схема БД не меняются; schema/column checks не включаются в publish.

## Воспроизведение

```powershell
& tools/Publish-DocViewStand.ps1 -SharedRuntime
```

Новая отдельная папка: `C:\docView_migration\publish\DocView-win-x64-<timestamp>`.
`-Destination` допускает другой пустой каталог вне checkout; скрипт не удаляет
существующие файлы. Без `-SharedRuntime` — независимые self-contained runtime;
`-UncompressedMain` отключает compression этого main bundle.
[Решение и ограничения](adr/0010-private-application-runtime.md).

```text
DocView.Presentation.Wpf.exe          # single-file
appsettings.json
ImagingWorker/DocView.Imaging.Worker.exe  # single-file в shared режиме
BrowserHost/DocView.Browser.Host.exe  # single-file host + физические CEF зависимости
Runtime/                             # один .NET10 + WindowsDesktop runtime
licenses/
publish-receipt.json
README.txt
```

Переносить весь комплект. Runtime не включает SDK, ASP.NET или другие версии.
SDK-термин отдельных EXE — framework-dependent; комплект автономный, установка
системного .NET не нужна. Vendor native PDB исключены, наши managed symbols
embedded; native CEF files, все его языки и лицензии сохранены. Trimming/AOT/full
content extraction выключены. Production native prerequisites проверяются B20.

Запуск: main EXE двойным кликом или `--demo` для synthetic adapters. CLI:
`--full-page-cache false`, `--log-directory <absolute-local-path>`, `--log-level Debug`,
`--debug-console`. Default cache OFF, email OFF; Logging.DisableAnonymization=true, RetentionDays=3 (hard1–3/max72h), SqlErrors.ShowNotifications=true. Journals: date/run GUID, common SQL duplicate admission30s.
Native/domain database configuration: independent DS_user/DS_doc/DS_person/DS_buh full values; each current HKCU SOFTWARE Kesco key wins, same process env only when absent. No default localhost/catalog/auth or derived connection. See docs/database-connection-requirements.md. Previous sealed packages predate this contract; further publication USER_DEFERRED until exact B integration/review. Secrets never enter package/receipt.

## Проверка

```powershell
$exe = 'C:\docView_migration\publish\DocView-win-x64-<timestamp>\DocView.Presentation.Wpf.exe'
& tools/Test-DocViewNativeContent.ps1 -Executable $exe
& tools/Test-DocViewContent.ps1 -Executable $exe
```

Независимый supervisor, finite step/overall deadlines, scoped UIA и actual process
exit. Driver допускает только receipt-validated main в dedicated sibling publish
directory, не arbitrary external apps. Native scenario: guarded synthetic SQL,
PDF/TIFF, compressed 116737622-byte/200-page TIFF, bounded thumbnails, unchanged
source hashes. Chromium: owned loopback fixture, independent windows, pending
HTTP/render cancellation, descendant shutdown. Actual coreclr должен быть из
пакетного runtime. Артефакты/скриншоты TEMP, не Git.

Shared publication `DocView-win-x64-20261005-000508`: native SQL/PDF/TIFF GUI
passed (~34 s, 9 realized rows), actual Chromium GUI passed (~90 s, pending HTTP/
render cancellation, independent windows). Main/imaging/browser loaded the exact
private coreclr. Source hashes unchanged, actual process shutdown passed, no
unexpected dialogs/error/fatal. Main 27484119 bytes, BrowserHost 262187 bytes,
total 652454913 bytes (~622 MiB); ZIP 266.1 MiB. Размер/SHA256 и smoke success —
receipt; ZIP has adjacent SHA256. Runtime modules observed on this VM, not a clean
machine installation test. Host screenshot inspected; PrintWindow did not capture
the cross-process CEF child pixels, so it does not establish page-paint/visual parity.
Native browser navigation/request and owner lifetime are the verified contracts here.
Artifacts: `%TEMP%/docview-native-content-ui-f34d2202cf4d40a2b6c3ef0318347e71`
and `%TEMP%/docview-content-ui-18af2562448647ce80ea14b755837e17`.
Baseline independent-runtime publication тоже passed native viewer GUI. Ранний
compressed вариант остановил тест на cached module inspection, не доказанный
application failure; probe исправлен Refresh перед module snapshot.

Не проверены clean Windows/VC++ prerequisites, signing/installer, production
SMTP/URL/native master и SQL2008R2 deployment parity.
