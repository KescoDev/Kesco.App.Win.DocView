# Локальный SQL-стенд — baseline после установки 08.10.2026

Источник: [отчёт А](../audits/agent-a-legacy-master-archive-save-stand-2026-10-08.md), опубликован в `b6d8170b303201700403decdc0f3891e24fb9b8c` (installation handoff `27c21334a5696e46ffb730d6256a62b961bd34aa`). Пользователь сам выполнил administrative installer по своему поручению; А исправил sp_GetIP и выполнил продолжение smoke. Координатор проверил report/scripts, **не подключался к VM/SQL и не воспроизводил runtime**. Merge Git не применяет SQL/WSC изменения повторно.

## Новое состояние, которое заменяет прежнее «master отсутствует»

| Область | Сообщённое состояние | Что ещё не доказано |
| --- | --- | --- |
| Сервер/базы | localhost, SQL2022 Developer x64, Windows auth; master/Документы/Инвентаризация/Справочники | SQL2008R2 runtime |
| master | sp_GetIP, sp_FileSize, sp_CreateDocImage, sp_CopyDocImage, sp_Delete, sp_Delete_Документ, xp_SendIpMessage установлены | Полный metadata-dependent save/merge/delete из DocView |
| GetIP | LEN IPv4 BETWEEN 7 AND 15 вместо 11 AND 15; numeric lengths 7/9/11/15 проверены | DNS-ветка обычного HOST_NAME |
| COM/WMI | KescoDocs/KescoProcess/Deleter; activation/release и local root\\cimv2; remote WMI отвергается, events bounded 30s | Production remote WMI/delegation |
| Файлы | SQL→WMI size, перенос Temp→0000/00000001.tif и copy с совпадающим hash для synthetic 14 bytes | TIFF/PDF decode, реальный archive path из metadata, ACL обычного оператора, UI save→reopen |
| Уведомления | Настоящий loopback UDP от x64 Kesco_XP | Приём настоящим клиентом/полный business notification workflow |
| Параметры/права | Ole Automation Procedures=1, xp_cmdshell=1; local Domain Users role без автоматического membership | Нормальный non-sysadmin operator admission; sysadmin smoke этого не доказывает |
| Delete | Только equal-ID no-op sp_Delete, COM Deleter activation | Каскадное удаление и merge/form-trigger transaction effects |

DLL `C:\SCRIPTS\Kesco_XP.dll`, x64 SHA256 `5E658A3B4CC0D661EEAA4731C242D99B0A507A12C69D205E34FCC3989C536EF2`. Backup master COPY_ONLY/CHECKSUM и прежние options указаны в локальном `C:\SCRIPTS\install-receipt.json`; initial failed test receipt сохранён, последующий smoke — `%TEMP%\docview-master-repair-smoke.json`. Исходный пользовательский пакет не в Git и по прежнему пути отсутствует; установленные C:\SCRIPTS/SQL объекты сохраняются. Нельзя запускать установщик в надежде восстановить отсутствующий source package.

## Точечная проверка для MERGE-VAL-04

Прочитать install/repair smoke receipts и metadata **только названных объектов**/options, DLL и registered WSC paths. Сохранить безопасные hashes/факты; definitions с инфраструктурными данными и backup остаются локально. Убедиться, что GetIP fix установлен. Numeric GetIP regression можно выполнить отдельно read-only по runtime effects; не запускать Repair-GetIP, поскольку он может ALTER процедуру. Не вызывать Install-* -Apply, не менять роли/права/options, не восстанавливать master backup и не пересоздавать package. Default preflight Install-Master зависит от отсутствующей исходной копии; это не доказательство отсутствия runtime.

При повторе file smoke — отдельный synthetic owned directory, только локальные endpoints, без existing document rows/каскадов; описать требуемую elevation как отдельную границу, не обходить её. Разрешено использовать уже опубликованное smoke evidence и явно обозначить, что оно не повторялось на новом checkout. Полный schema/column scan по-прежнему выключен.

## Следующий B13/B14 пакет

У владельца Б теперь есть основание внедрять исходный `Документы.dbo.sp_ИзображенияДокументов_InsUpd → master` путь, а не удерживать blanket gate missing master. До реализации прочитать действующие тела procedures/WSC и legacy call chain. Сохранить original SQL2008R2-compatible client parameters/write targets/server-owned audit поля; клиент не заменяет server file move новым workflow. Учесть, что metadata commit и master file effect могут иметь разные точки отказа: без автоматического повторного dispatch после timeout.

Native save→metadata/file verification→reopen, existing/new image/form/subset/remainder, actor permissions, original journal recovery, follow-ups, полный source-backed merge/delete contract — обязанности завершения, не выполненные этим merge. Наличие installed sp_Delete не разрешает удалять чужие данные для проверки. Native EWS/UDC/scanner/fax contracts этой установкой не появляются.

Симулятор остаётся для fault-tests. Прежние отчёты «зависимости отсутствуют» исторические: актуальна эта baseline; установленный runtime и ещё неподключённый product adapter — разные состояния.
