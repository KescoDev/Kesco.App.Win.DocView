# DocView.Persistence.SqlServer

SQL Server реализация IArchiveReader для дерева, рабочих документов и карточки.
Зависит от Application и DataAccess; WPF подключает её только в composition root.
SqlArchiveReader содержит mapping/перевод ошибок, ArchiveSql — параметризованные
запросы. Прямые подключения и вызовы Dapper здесь запрещены.

Сохраняет авторизацию legacy views и fn_ТекущийСотрудник, null ID корневой папки,
смещение времени сообщения и бухгалтерские отметки без фильтра по лицу.
ROW_NUMBER обеспечивает ограниченную загрузку. Несколько чтений не образуют
транзакцию. SqlFolderWriter реализует IFolderWriter: повторная проверка текущего
SID/собственника, блокировка строки и переименование через legacy view в транзакции
DataAccess, с сохранением штатных триггеров. Проверки: FolderSqlStandTests.
Синтаксис рассчитан на SQL Server 2008 R2,
но фактический запуск подтверждён только на SQL Server 2022.

Контракт и ограничения: [сценарий](../../docs/features/workspace-browser.md).
Проверки: PersistenceTests и SqlStandTests в DocView.Tests.

SqlStandImageCatalog реализует IDocumentImageCatalog: основное изображение,
авторизованные views и повторная проверка папки, сохранённый поворот страницы,
до 16 копий архива с сервером текущей машины. Только read-only SELECT.
Production discovery/репликация не реализованы; локальный каталог стенда не
маскирует их симулятором. SQL/mapping также проверяется SqlStandTests.
