# SMB/UNC стенд сохранения

Пользователь разрешил 04.10.2026 создать тестовые SMB-шары на этой VM и при
необходимости включить компоненты. Проверено: LanmanServer уже Running,
SMB2/3 enabled, SMB1 disabled; дополнительных компонентов сейчас не требуется.
Текущий Codex terminal не elevated. Создание share требует запуска готового
скрипта в **Windows PowerShell от администратора**:

```powershell
& 'C:\docView_migration\docView\tools\Initialize-DocViewSmbStand.ps1'
```

| Назначение | Значение |
| --- | --- |
| UNC root | `\\localhost\DocViewMigration_SaveSim` |
| Отдельный simulator root | `C:\docView_migration\TestArchive\SmbSaveSimulator` |
| Права | Invoking Windows account: Modify/Change; administrators/SYSTEM: управление; без Everyone/guest |
| Протокол | Имеющийся SMB2/3; тестовая share требует SMB3 encryption |
| Изоляция | Legacy, repository и `TestArchive\v1` не расшариваются; SQL schema/configuration не меняются |
| Состояние | Скрипт подготовлен; elevated creation и actual UNC IO ещё не подтверждены |

Скрипт не включает SMB1, не меняет firewall/service/protocol settings, отказывается
от foreign directory/share/reparse target и не удаляет тестовые файлы. Marker
устанавливает только принадлежность setup-каталога, не ownership результата save.
Повторный запуск проверяет share path/access/encryption; требует ту же invoking
учётную запись. Запуск под иной admin account не предоставляет рабочему account
права автоматически: учётную запись для проверки нужно согласовать/проверить явно.

После создания проверить actual create/write/flush/read/rename/delete в отдельном
operation GUID-каталоге под UNC через конечный внешний процесс. Файлы/leases
сохранять по B13 phase contract; lost network response не даёт права повторить
server write или удалить unknown staging. Локальная loopback-share проверяет
UNC/filesystem поведение, **не** удалённую сеть, SMB outage, SQL2008R2/native archive
или production privileges. File-fault simulator и реальные SMB проверки разделять.
