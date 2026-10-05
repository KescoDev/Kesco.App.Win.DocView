# B09 — восстановление server-visible передачи папки (DIV-033)

05.10.2026. Задание до исправления provider. Источник: активный
`DocumentDALC.ShareArchiveFolder` (строки1777–1787), original
`sp_ПередатьАрхивнуюПапку` из неизменного SQL-снимка.

Legacy выполняет StoredProcedure RPC с `@Path` VarChar и
`@КодСотрудника` Int без явно заданного Size и без outer client transaction.
Процедура сама читает vwНастройки, получает состав через sp_DocsList,
вставляет только исходные три поля ПраваДокументы, фильтрует защиту/дубликаты
и возвращает число добавленных прав. Собственный INSERT нового клиента
подменил этот server workflow; его требуется удалить.

1. До dispatch обычный read проверяет registered principal, captured preferences,
   получателя и существование выбранного type/person. Preflight не пишет,
   не берёт UPDLOCK/HOLDLOCK и не создаёт новую transaction.
2. Один original RPC через INonQueryDatabaseExecutor с exact wire descriptors.
   Добавленный клиентом ReturnValue parameter лишь наблюдает существующий
   RETURN @Cnt, не добавляет вход/поле/серверный effect.
3. Successful nonnegative Int32 return — actual ChangedCount, в том числе0.
   NOCOUNT/-1 affected rows не является ошибкой. Нет собственной вставки grants,
   DDL, retry или изменений work/ownership.
4. Preflight и original RPC не атомарны. Исходная процедура использует настройки
   на момент исполнения. Не обещать CAS до commit: race с другим legacy-сеансом
   остаётся исходным ограничением; полное устранение потребовало бы изменения
   server contract. До dispatch известный конфликт отклоняется.
5. После entered RPC cancellation/failure/invalid return требуют reconciliation,
   а не вывода «прав не записано». Выходы не превращать в success при failure.
   Existing ViewModel quarantine сохраняется; явный reload перед повтором.

Проверка: существующий synthetic rollback fixture получает test-only nonquery
boundary на своей connection/transaction. Это изоляция теста, не production
стратегия. Регрессия исполняет неизменную original procedure, проверяет actual
grant count, duplicate0, protected exclusion, unchanged Work и preflight conflict.
SQL Server2008R2 и production corpus отдельно не подтверждены.

Выполнено:22 catalog/type SQL + existing architecture tests PASS,0 SKIP,20s;
protected exclusion, duplicate0 и settings conflict проверены original procedure.
Все test effects rollback. Release compilation0 warnings/errors.
