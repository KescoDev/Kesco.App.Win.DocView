# Координатору: серверные зависимости сохранения изображений в архив развёрнуты

08.10.2026. Агент А, ветка `codex/agent-a-b15-b18`. Развёртывание выполнено по прямому поручению пользователя на текущей VM; пользователь выполнил административный установщик, А исправил `sp_GetIP` и проверил продолжение цепочки.

**Стенд готов по зависимостям legacy master/WSC/Kesco_XP для внедрения реального сохранения изображений в архив. Отсутствие этих компонентов больше не является основанием использовать только симулятор сохранения.** Координатор может поручать владельцу B13 подключение штатного серверного пути сохранения. Подтверждена работа настоящих SQL-процедур, COM/WMI и native UDP-библиотеки; продуктовый save adapter этим отчётом не объявляется реализованным или принятым.

## Установлено и проверено

Все базы находятся на `localhost`: `master`, `Документы`, `Инвентаризация`, `Справочники`. SQL Server 2022 Developer x64, Windows authentication. После установки повторно прочитаны точные семь объектов и необходимые server options; полная проверка схемы не запускалась.

| Зависимость | Фактическое состояние |
| --- | --- |
| `master.dbo.sp_GetIP` | Установлена; исправлена нижняя граница длины IPv4 с11 на7. Проверены строки длиной7/9/11/15, включая127.0.0.1; результат без DNS/UDP-вызова |
| `master.dbo.sp_FileSize` | Реальный SQL→COM→WMI вызов вернул точные14bytes синтетического файла |
| `master.dbo.sp_CreateDocImage` | Реальный SQL→KescoDocs→WMI перенос из `Temp` в архивную структуру `0000/00000001.tif`, проверены размер и timestamp output; исходный временный файл удалён процедурой |
| `master.dbo.sp_CopyDocImage` | Реальный SQL→KescoDocs→WMI copy; SHA256 исходного и полученного файла совпали |
| `master.dbo.sp_Delete` | Установлена; проверен только безопасный equal-ID no-op, каскадное удаление не выполнялось |
| `master.dbo.sp_Delete_Документ` | Установлена; удаление/слияние реальных документов не запускалось |
| `master.dbo.xp_SendIpMessage` | Extended procedure загружает `C:\SCRIPTS\Kesco_XP.dll`; настоящий UDP-пакет принят на случайном loopback port, адрес отправителя и точные bytes проверены |
| `KescoDocs`, `KescoProcess`, `Deleter` | Три WSC зарегистрированы; SQL `sp_OACreate`/`sp_OADestroy` всех трёх компонентов прошли; `KescoDocs.IsWorkingTest()` вернул `OK` |
| Windows/native runtime | VC++2010 x64 `msvcr100.dll`, VBScript, WSC `scrobj.dll`, SQL `opends60.dll` доступны |
| SQL options | `Ole Automation Procedures=1`, `xp_cmdshell=1`; исходному `sp_GetIP` остаётся нужна DNS-ветка через xp_cmdshell для ненумерического HOST_NAME |

SHA256 установленной **x64** Kesco_XP: `5E658A3B4CC0D661EEAA4731C242D99B0A507A12C69D205E34FCC3989C536EF2`. x86 DLL сохранена отдельно и не загружается в x64 SQL Server. Перед установкой создан backup `master` с `COPY_ONLY/CHECKSUM`. Сведения о backup и прежних options находятся в локальном `C:\SCRIPTS\install-receipt.json`.

## Привязка к локальному стенду

По прямому поручению пользователя ссылки на внешние SQL-серверы заменены на `localhost`. `Deleter.GetConnectionString` также отклоняет удалённые имена из metadata. WMI использует локальный `root\cimv2`, impersonation3 без доменного Kerberos/delegation; удалённый WMI-вызов проверенно отвергается. Ожидание WMI process events ограничено30секундами.

На недоменной VM `[Domain Users]` создана как локальная database role для предоставленных grants, без автоматического добавления участников. Проверки выполнялись под текущим Windows login с SQL sysadmin и через действующую учётную запись SQL service `NT SERVICE\MSSQLSERVER`. Firewall, linked servers и схемы прикладных таблиц не менялись.

## Доказательства и граница готовности

Исходный запуск `Test-Master.ps1` прошёл COM activation, затем остановился на legacy-дефекте `sp_GetIP`:127.0.0.1 короче11символов и ошибочно уходил в nslookup. Ошибка исправлена в исходном SQL-файле и установленной процедуре, прежнее определение сохранено в приватном TEMP. Затем отдельно выполнены и прошли проверки GetIP, WMI FileSize, CreateDocImage, CopyDocImage, UDP и no-op delete. Первый failed receipt не переписан как успешный.

- Первоначальный receipt: `C:\SCRIPTS\test-2c4209a3\test-receipt.json`.
- Продолжение smoke после исправления: `%TEMP%\docview-master-repair-smoke.json` пользователя агента; перечисляет PASS создания/копирования/UDP/no-op.
- Исправление и воспроизводимая IPv4-регрессия: [Repair-GetIP.ps1](../../tools/stand/legacy-master/Repair-GetIP.ps1).
- Установка и проверка: [инструкция](../../tools/stand/legacy-master/README.md), [Install-Master.ps1](../../tools/stand/legacy-master/Install-Master.ps1), [Install-Dependencies.ps1](../../tools/stand/legacy-master/Install-Dependencies.ps1), [Test-Master.ps1](../../tools/stand/legacy-master/Test-Master.ps1).

Smoke использовал отдельный принадлежащий установке каталог и14байтов синтетического файла. Это проверка реального server-side файлового пути, а не проверка валидности TIFF, полноты rendered image, актуального пути архива из БД или end-to-end сохранения из UI. При внедрении B13 остаётся проверить реальные archive path/ACL, обычного оператора без sysadmin, metadata/транзакции/side effects исходного SQL workflow, корректность сохранённого TIFF/PDF и повторное открытие. DNS-ветка GetIP с обычным именем машины и доставка уведомления настоящему клиенту DocView отдельно не проверены; UDP проверен loopback-приёмником.

Исходный пользовательский пакет и DLL не добавлялись в Git. При повторной установке требуется доступная копия `legacy_addons/master` либо явный `-SourceDirectory`; на момент подготовки отчёта исходного каталога по прежнему пути уже нет, установленный `C:\SCRIPTS` и runtime-проверки сохраняются. Отчёт не восстанавливает и не переносит пользовательские файлы автоматически.

**Следующее действие координатора:** внедрение/интеграционная проверка реального archive-save пути у владельца B13 с использованием установленных master/WSC/Kesco_XP. Симулятор может остаться инструментом fault-тестов, но наличие только симулятора больше не объясняется отсутствием этих серверных зависимостей. Product/editor/shared-файлы А в рамках развёртывания не менял; пользовательский untracked `DocumentEditingHostService.cs` сохранён.
