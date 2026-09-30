# DocView.Persistence.SqlServer

SQL Server реализация IArchiveReader для дерева, рабочих документов и карточки.
Зависит от Application и DataAccess; WPF подключает её только в composition root.
SqlArchiveReader содержит mapping/перевод ошибок, ArchiveSql — параметризованные
запросы. Прямые подключения и вызовы Dapper здесь запрещены.

Сохраняет авторизацию legacy views и fn_ТекущийСотрудник, null ID корневой папки,
смещение времени сообщения и бухгалтерские отметки без фильтра по лицу.
ROW_NUMBER обеспечивает ограниченную загрузку. Несколько чтений не образуют
транзакцию; записи не реализованы. Синтаксис рассчитан на SQL Server 2008 R2,
но фактический запуск подтверждён только на SQL Server 2022.

Контракт и ограничения: [сценарий](../../docs/features/workspace-browser.md).
Проверки: PersistenceTests и SqlStandTests в DocView.Tests.
