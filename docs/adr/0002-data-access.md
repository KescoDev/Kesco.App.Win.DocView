# ADR 0002: ADO.NET + Dapper и отдельная сборка исполнения БД

Дата: 2026-09-30. Статус: реализовано для первого сценария чтения.

## Контекст и решение пользователя

Пользователь выбрал ADO.NET + Dapper и потребовал вынести соединения, выполнение
запросов и обработку ошибок БД в отдельную сборку. В качестве основы предложен
[Clayzor.Lib.DALC](https://github.com/postnn/Clayzor.Lib.DALC).
Бизнес-контракты должны допускать PostgreSQL, production SQL — SQL Server 2008 R2.

## Рассмотренные варианты

1. Прямой ADO.NET/Dapper в каждом репозитории: дублирует lifecycle и обработку
   ошибок; не соответствует требованию отдельной точки исполнения.
2. Подключение Clayzor без изменений: изучена ревизия
   `fbd8eca5c403415a5e9cb965ea2007f9e9fd3ca2`, лицензия Apache-2.0.
   DbManager использует ленивое общее соединение, синхронный Open, не принимает
   CancellationToken в изученных query API; некоторые сбои возвращают пустой
   результат/default. Error-handler получает connection string, SQL и параметры.
   Это требует адаптации для отзывчивости, явных ошибок и защиты журналов DocView.
3. Собственная небольшая сборка с аналогичной границей исполнения и явным async
   контрактом: выбран этот вариант. Код Clayzor не скопирован, пакет не подключён.

## Реализация

`DocView.DataAccess.IDatabaseExecutor` принимает именованную операцию, SQL,
параметры и отмену. `SqlDatabaseExecutor` владеет отдельным pooled connection
на вызов, OpenAsync, CommandDefinition, command timeout и освобождением ресурсов.
SqlException классифицируется здесь; наверх передаются вид ошибки и operation ID.
Ошибка не превращается в успешный пустой ответ. Не выполняются автоматические
retry, SQL не строится из пользовательских значений.

`DocView.Persistence.SqlServer` владеет SQL и mapping, но не открывает соединения
и не вызывает Dapper напрямую. Application видит IArchiveReader, нейтральные
модели и ArchiveAccessException. WPF вызывает Application через presentation state.
Операции записи и транзакционный API добавляются после анализа бизнес-границ;
первый сценарий не заявляет транзакционную согласованность нескольких чтений.

Зафиксированы версии Dapper 2.1.89 (Apache-2.0), Microsoft.Data.SqlClient 6.1.7
(MIT), Microsoft.Extensions.Logging / Logging.Abstractions 10.0.12 (MIT).
Ссылки: [Dapper](https://github.com/DapperLib/Dapper),
[SqlClient](https://github.com/dotnet/SqlClient),
[матрица поддержки Microsoft](https://learn.microsoft.com/en-us/sql/connect/ado-net/sqlclient-driver-support-lifecycle?view=sql-server-ver17).

## Последствия и ограничения

Нет общего mutable connection на всё desktop-приложение и зависимости от MARS.
CancellationToken проходит до драйвера. Буферизация Dapper разрешена только для
ограниченных результатов; больших файлов и страниц изображений в этом API нет.
Provider SQL и настройки подключения останутся отдельными для разных DBMS.

Выбор SqlClient 6.1.7 не доказывает совместимость с SQL Server 2008 R2: текущая
матрица Microsoft не подтверждает эту старую версию сервера. SQL использует
ROW_NUMBER и совместимые конструкции, но нужен отдельный реальный стенд 2008 R2
для проверки подключения/TLS, типов, отмены и запросов. Изоляция DataAccess
позволяет заменить драйвер или добавить согласованный совместимый адаптер,
не переписывая Application/UI. Production-совместимость пока не заявляется.

Проверки: mapping Unicode/null, параметризация и look-ahead страниц, классификация
ошибок, отсутствие raw SQL в исключении, отмена, command timeout и повторный
запрос после отмены. SQL-тесты работают только с локальным стендом и не меняют
схемы или строки приложения.
