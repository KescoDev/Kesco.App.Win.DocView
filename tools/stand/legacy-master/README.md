# Установка legacy master на локальном стенде

Пакет пользователя: `legacy_addons/master`. Все SQL-подключения — `localhost`, Windows authentication. Исходная копия сохранена вне репозитория перед изменениями. `TITAN` заменён на `localhost` в `sp_Delete_Документ.sql`, `DIONE` — на `localhost` в `Deleter.wsc`. В `GetConnectionString` отклоняются удалённые серверы, включая значения из таблицы связей. WMI использует локальный `root\cimv2`, impersonation3 без Kerberos/delegation; удалённые WMI-имена отклоняются. Ожидание WMI process events ограничено30секундами вместо бесконечного NextEvent. SQL-файлы сохраняют Windows-1251, WSC — UTF-8 BOM.

08.10.2026: preflight текущего стенда PASS: SQL Server2022 Developer x64, три базы online, SQL sysadmin, семь объектов отсутствуют. VC2010x64 (`msvcr100.dll`), VBScript, WSC runtime и SQL `opends60.dll` уже присутствуют. Проверены активация всех трёх WSC через локальный script moniker, IsWorkingTest, фактический WMI FileSize и отказ удалённого WMI. Пользователь выполнил elevated установку. После исправления sp_GetIP подтверждены SQL/WMI FileSize, CreateDocImage, CopyDocImage с точным SHA256, настоящий loopback UDP из Kesco_XP и безопасный equal-ID no-op sp_Delete. Исходный failed receipt сохранён, продолжение smoke — в локальном TEMP/docview-master-repair-smoke.json.

В **64-bit Windows PowerShell от администратора**:

```powershell
Set-Location C:\docView_migration\docView
& .\tools\stand\legacy-master\Install-Dependencies.ps1 -Apply
& .\tools\stand\legacy-master\Install-Master.ps1 -Apply
& .\tools\stand\legacy-master\Test-Master.ps1
```

Без `-Apply` первые два скрипта только проверяют окружение. Установщик делает `COPY_ONLY/CHECKSUM` backup `master` в штатный SQL backup directory, создаёт защищённый `C:\SCRIPTS`, регистрирует три WSC в 64/32-bit COM, копирует x64 DLL как `Kesco_XP.dll` и сохраняет x86 DLL отдельно. Не перезапускает SQL/Windows, не меняет firewall/linked servers/прикладные таблицы. При конфликте с существующим чужим `C:\SCRIPTS` или одноимёнными SQL-объектами отказывает, не затирая их. Повторная установка собственного пакета обновляет процедуры, но отказывается менять уже установленную DLL на другие bytes без отдельного unload/restart.

Устанавливаются шесть процедур `sp_GetIP`, `sp_FileSize`, `sp_CreateDocImage`, `sp_CopyDocImage`, `sp_Delete`, `sp_Delete_Документ` и extended procedure `xp_SendIpMessage`. Сохраняются предоставленные тела SQL и grants; на недоменном стенде `[Domain Users]` — отдельная database role без автоматически добавленных членов. Текущий Windows login уже SQL sysadmin. Для других операторов членство надо назначить явно. `Ole Automation Procedures` и `xp_cmdshell` включаются как прямые зависимости исходного пакета; прежние значения и backup записываются в `C:\SCRIPTS\install-receipt.json`. `show advanced options` возвращается к прежнему значению.

Проверка: SQL COM activation/release всех трёх компонентов, WMI-размер синтетического файла, CreateDocImage/CopyDocImage с точным hash, GetIP для loopback client и настоящий UDP-пакет от DLL на случайный loopback port. Полноценное каскадное удаление/слияние существующих документов не запускается; `sp_Delete` проверяется только безопасным equal-ID no-op, а `Deleter` — созданием COM. Metadata-dependent business workflow остаётся отдельным тестом. DNS-ветка `sp_GetIP` с обычным именем рабочей станции не считается проверенной numeric-loopback тестом. Fixtures/receipt сохраняются в отдельном `C:\SCRIPTS\test-*`.

Если на другом стенде отсутствует VC2010x64, скачать `vcredist_x64.exe` из [официального Microsoft Download Center](https://www.microsoft.com/en-us/download/details.aspx?id=26999) и выполнить:

```powershell
& .\tools\stand\legacy-master\Install-Dependencies.ps1 -Apply -Vc2010X64Installer 'C:\Installers\vcredist_x64.exe'
```

Проверяется Microsoft Authenticode; установка без автоперезагрузки. При отсутствии VBScript скрипт находит штатный Windows capability и устанавливает его через DISM. При отсутствии SQL `opends60.dll` нужна repair SQL Server, отдельные DLL из интернета не загружаются. x86 VC++ не требуется для x64 SQL DLL; x86 бинарник не загружается при этой установке.

Механизмы регистрации: [Microsoft regsvr32](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/regsvr32), [Microsoft sp_addextendedproc](https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-addextendedproc-transact-sql), [Microsoft Windows capability installation](https://learn.microsoft.com/en-us/powershell/module/dism/add-windowscapability).

## Исправление sp_GetIP

В исходном SQL была ошибочная нижняя граница IPv4 `LEN BETWEEN 11 AND 15`: loopback `127.0.0.1` (9символов) уходил в nslookup и приводил к отказу. В исходном файле и установленной master.dbo.sp_GetIP изменена только нижняя граница на7. Проверены адреса длиной7/9/11/15; это parsing checks, пакеты по этим адресам не отправляются. Для уже установленного пакета на другом таком же стенде:

```powershell
& .\tools\stand\legacy-master\Repair-GetIP.ps1
```

Windows elevation для этой отдельной правки не требуется; нужны localhost Developer Edition и SQL sysadmin. Существующее определение сохраняется в приватном TEMP перед ALTER. При неизвестном тексте процедуры скрипт отказывает; повторный запуск уже исправленного варианта только проверяет. Обычная повторная установка тоже использует исправленный SQL-файл. Это минимальное исправление длины, не новая полная IPv4-валидация и не изменение DNS-ветки.