# B09 — восстановление server-visible settings pattern (DIV-034)

05.10.2026. Пользователь поручил исправить явные нарушения после уточнения:
паттерны доступа с точки зрения серверной СУБД сохраняются. Это не массовый
rollback всех DIV. Источник: SettingsDALC.GetSettings/ReloadSettings/SetSettings,
UserSettings.Load/Reload и original `sp_Настройки` из неизменного SQL-снимка.

## Установленное нарушение

Legacy Load выполняет один original stored-procedure call без клиентской
transaction. Процедура создаёт отсутствующие настройки (INSERT только КодЛица;
SID/defaults принадлежат серверу), восстанавливает допустимую организацию,
обновляет/создаёт ПоследняяАктивностьСотрудника и возвращает vwНастройки.
Reload затем читает без повторного initialization/activity write.
Новый ReadSession был обычным SELECT и пропускал все эти эффекты. Кроме того,
SavePreferences при expected=null самостоятельно INSERT-ил SID/default settings.

## Правка и границы

1. Один owned initial Load на lifetime SqlCatalogStore через существующий
   INonTransactionalDatabaseExecutor: exact `sp_Настройки`, StoredProcedure,
   без параметров, новой client transaction, retry или DDL. Returned settings
   потребляются внутри DataAccess; текущая catalog projection читается после.
2. Concurrent initial readers разделяют один Task; dependency execution вне lock.
   Первая отмена владеет принятой инициализацией, остальные могут отменить своё
   ожидание. Failure остаётся наблюдаемым; следующий read не повторяет partial
   initialization скрытно. Новый store — explicit new session, не retry loop.
3. После успешного Load ReadSession использует прежнюю read-only projection,
   как original ReloadSettings. Actor/caption mapping выше provider не меняется.
   Desktop startup вызывает owned InitializeSessionAsync до загрузки Work/
   уведомлений; original settings operation не откладывается до открытия Archive.
   Это не eager catalog/docs/visual load: загружается только small session state.
4. SavePreferences прежде обеспечивает original Load. Cold expected=null получает
   actual initialized preferences как CAS baseline; explicit UI read уже передаёт
   nonnull captured baseline. После этого **UPDATE только существующих пяти
   preference fields**, original SID используется только в WHERE. INSERT/default/
   activity/client SID assignment не выполняются provider SQL.
5. Pins и чужие settings columns остаются нетронутыми. CAS/freshness checks
   сохраняются как client safety вокруг existing preference update; они не
   разрешают новые fields. No new schema/full/column build checks.

## Проверка

Существующий rollback-only SQL fixture дополнить тем же autocommit-port
интерфейсом для исполнения под **внешней тестовой rollback transaction**.
Это fixture isolation, не production transaction и не доказательство native
file-save boundaries. Регрессии: initial defaults/employer organization/activity,
последующий read без activity update, CAS с сохранением unrelated settings,
lookup без settings side effects если initial Load не запрошен. Synthetic stand
только; все test effects rollback. Source consistency/format/build отдельно.

Выполнено:49 focused SQL/property/architecture tests PASS,0 SKIP,20s;
Release compilation0 warnings/errors. Полная схема/колонки не проверялись.
