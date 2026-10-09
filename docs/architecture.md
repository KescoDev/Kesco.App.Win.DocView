# Архитектура нового DocView

Новая реализация .NET 10 / WPF строит интерфейс в C#, без XAML и WinForms.
Реализованные сценарии и оставшиеся ограничения учитываются в
[реестре миграции](migration-progress.csv): рабочий архив, операции с папками и
расположениями, замещения, сообщения, история, уведомления и страничный PDF/TIFF preview.

Физическая структура `src` и правила группировки частичных классов описаны в
[карте исходников](source-layout.md). Папки не изменяют границы сборок и namespace.

## Границы сборок

В разработке обязателен MVVM по требованию пользователя 02.10.2026; прежняя
формулировка MVC заменена. Domain/Application образуют Model, Presentation.Core —
переносимые ViewModels и их сервисы, WPF-окна/controls — View. Observable классы
с ролью presentation state называются ViewModel; чистые координаторы остаются
сервисами. SQL в них не переносится.
ArchiveShellViewModel владеет правилами доступности общих команд, AsyncUiCommand
наблюдает выполнение/ошибку/отмену без WPF CommandManager. PreviewViewModel
владеет командами и вводом страницы; FolderNameEditorViewModel и
SharedFolderMembershipViewModel — detached input и подтверждённым действием.
View связывает эти свойства/команды и переводит события focus/selection/scroll.
Результат и пределы промежуточной проверки: [MVVM-аудит](audits/mvvm-intermediate.md).
ArchiveInteractionService координирует прочтение перед открытием отправки,
выбор следующего документа и обновление после общей истории.

Domain/Application/Presentation.Core используют обычный net10.0 без UI-framework.
При замене WPF на Avalonia переиспользуются эти слои; заменяются визуальное дерево,
bindings/input, dispatch, преобразование PageFrame в UI-изображение и composition.
ArchitectureTests проверяют зависимости скомпилированных общих сборок. Это не
доказывает переносимость Windows job/native adapters: для другой ОС их нужно
реализовать отдельно. Avalonia сейчас не подключена.

| Проект | Реализованная ответственность | Зависимости |
| --- | --- | --- |
| DocView.Domain | Идентичности, иерархия, страницы, рабочие изменения/история, планы сообщений и правила валидации | Базовая библиотека .NET |
| DocView.Application | Чтение/запись архива, папки/расположения/сообщения, история, preview и notification lifecycle; нейтральные порты, deadline и диагностика | Domain, Imaging.Contracts, Logging.Abstractions |
| DocView.Presentation.Core | MVVM: наблюдаемое состояние, переносимые команды/навигация, сервисы очередей и защита от устаревших результатов | Application; без UI framework |
| DocView.Presentation.Wpf | Главное окно, дерево, таблица, карточка, UI actions и composition root | Presentation.Core и сборки, подключаемые только в Program |
| DocView.DataAccess | Единственная точка соединений, ADO.NET/Dapper, выполнения и классификации ошибок БД | SqlClient, Dapper, Logging.Abstractions; без бизнес-слоёв |
| DocView.Persistence.SqlServer | SQL авторизованных legacy views, параметры, mapping и перевод ошибки в контракт Application | Application, DataAccess |
| DocView.Simulation | Явный тестовый архив с 125 синтетическими документами | Application |
| DocView.Infrastructure | Журналы, ProcessPageRenderer, Windows job, адресация архивных файлов | Application |
| DocView.Imaging.Contracts | Ограниченные DTO кадра/IPC | Базовая библиотека .NET |
| DocView.Imaging | PDFium/LibTiff, страничное декодирование | Imaging.Contracts, кодеки |
| DocView.Imaging.Rasterization | Переносимая отрисовка аннотаций SkiaSharp/HarfBuzz | Imaging.Contracts; без UI/БД |
| DocView.Imaging.Worker | Изолированный host, stdin/stdout protocol | Imaging, Imaging.Rasterization; без WPF/БД |

`Program` создаёт объекты и внедряет зависимости через конструкторы. WPF event
handlers вызывают presentation model; SQL, драйверы и файловые операции в них
отсутствуют. Подключение конкретного провайдера в composition root не разрешает
обходить Application. Инструмент UI Automation не является зависимостью продукта.

Все мигрируемые use cases/адаптеры используют единый Microsoft ILogger provider:
Serilog bounded async JSONL, ротация/retention, безопасный structured context.
Production Error/Critical дополнительно могут отправлять HTML с полным стеком через
owned MailKit/TLS queue; defaults Information/system Warning, стенд не отправляет.
Domain остаётся чистым, ошибки его правил наблюдает Application. Контракт,
ограничения и privacy: [логирование](logging.md), [ADR 0005](adr/0005-common-logging.md).

Для PostgreSQL потребуется новый IArchiveReader и соответствующий механизм
исполнения в границе DataAccess. Domain/Application/Presentation не получают
SQL, SqlConnection, DataTable или исключения драйвера. PostgreSQL-провайдер
и Integrations ещё не реализованы; пустых проектов-заглушек для них нет.

## Поток чтения и владение

`MainWindow → ArchiveViewModel → ArchiveBrowser → IArchiveReader`.
SQL-реализация вызывает `IDatabaseExecutor`, который единолично создаёт,
асинхронно открывает и освобождает pooled connection для каждого запроса.
Список ограничен 100 строками плюс одной проверочной строкой; запрос контракта
допускает максимум 200. Полное содержимое папки не буферизуется в приложении.
Дерево ограничено 10 000 папками: превышение выдаёт ошибку, а не скрытое усечение.
Запросы списка, дерева и карточки не составляют единую транзакцию. Повторная
проверка видимости выполняется в БД при каждом чтении; между чтениями данные
могут измениться. Записи используют ITransactionalDatabaseExecutor; транзакционные
границы различаются по сценарию и описаны в соответствующих feature-документах.

Выбор новых данных отменяет старый запрос и делает его результат неактуальным.
У навигации, карточки и preview по одному `LatestOperation`: максимум один выполняющийся
запрос в каждом слоте; новые ожидающие запросы отменяют предыдущие. Версия
запроса защищает состояние даже от провайдера, игнорирующего отмену. Presentation
вызывается с UI context и возвращается на него; Application и провайдеры не
захватывают Dispatcher. Все задачи наблюдаются вызывающей стороной.

Таймаут подключения стенда — 5 секунд, команды — 25, use case — 30. Deadline
передаёт отмену провайдеру; это не принудительное прерывание произвольного
адаптера, игнорирующего CancellationToken. При закрытии окно отменяет загрузку
и асинхронно ожидает её завершения. Автоматических повторов запросов нет.

## БД и ошибки

Пользователь выбрал **ADO.NET + Dapper** и отдельную сборку исполнения БД.
Обоснование и оценка Clayzor.Lib.DALC: [ADR 0002](adr/0002-data-access.md).
SQL остаётся в Persistence.SqlServer; SqlConnection и вызовы Dapper — только
в DataAccess. Ошибки SqlClient классифицируются централизованно, сохраняют
диагностический идентификатор и не превращаются в успешный пустой список.
Провайдер переводит их в нейтральный ArchiveAccessException. Пользовательская
отмена, deadline и недоступность архива различаются.

SQL сохраняет авторизацию legacy views и `fn_ТекущийСотрудник()`. Отсутствие
регистрации Windows SID даёт пустое рабочее пространство. Переключения на
синтетические данные при ошибке БД нет: адаптер выбирается только через `--demo`.
Настройки стенда берутся из process/User environment; по умолчанию Windows login,
альтернативный парольный вход требует `DOCVIEW_SQL_AUTH=SqlPassword`.
TrustServerCertificate разрешён конфигурацией только для localhost, `.` и
`(local)`. Это конфигурация стенда, не готовая политика production-развёртывания.

Запросы избегают синтаксиса новее SQL Server 2008 R2; страницы используют
ROW_NUMBER. Протокол драйвера/TLS и фактическое выполнение на 2008 R2 не проверены.
Успешный тест SQL Server 2022 и compatibility level 100 не доказывают совместимость.

## Наблюдаемость и проверка

Application и DataAccess пишут operation IDs, provider, начало/конец, длительность,
исход, отмену и безопасные диагностические признаки. Тексты SQL, параметры,
строки соединения, названия и содержимое документов не журналируются. Цепочки
исключений представлены именами типов; ошибки SQL — кодом, severity/state и
connection ID. Это сознательно ограничивает детализацию без утечки данных.

JsonFileLoggerProvider использует очередь на 256 записей с неблокирующим
TryWrite и счётчиком потерь. Один владеющий задачей worker пишет JSONL в
`%LocalAppData%\DocView\Logs`; файл ограничен 16 MiB на запуск. Ошибка sink не
заменяет исходное исключение. Закрытие дожидается очереди; гарантированной
доставки и очистки старых файлов пока нет.

Unit/service tests запускаются без WPF и БД. Отдельно включаются SQL integration
tests: чтение и обратимые записи на синтетическом стенде; UI проверяется на
интерактивной VM. Команды, результаты
и границы доказанного поведения: [tests](../tests/DocView.Tests/README.md).

## Следующие подсистемы

Просмотр TIFF/PDF использует [отдельный worker](adr/0003-isolated-imaging.md).
Каталог стенда пока поддерживает только локальные архивы. Production discovery,
репликация, аннотации и формы требуют продолжения миграции. Полный поиск,
редактирование/сохранение документа, печать, сканирование и внешняя почта остаются
в плане. Внутренние сообщения и прочтение реализованы; UDP использует отдельные
адаптеры и симулятор, с ограничениями [B07](features/notifications.md).

## Событийная обработка пакетных действий

Приоритет runtime — события и ограниченные асинхронные очереди, как закреплено
в AGENTS.md. WorkBatchViewModel (B04.02) использует Channel ёмкости 1, одного
consumer и явные Load/Apply events. Повторный UI-вызов получает текущую задачу;
периодического опроса нет. Stateful обработчик сохраняет presentation context,
провайдер выполняет SQL асинхронно через DataAccess. Shutdown закрывает writer,
отменяет I/O и дожидается принятых операций. Deadline зависимости допустим и не
служит механизмом запуска работы. Контракт и ограничения: [B04.02](features/work-batch.md).

WorkHistoryViewModel разделяет ту же событийную модель для истории главного окна:
Channel ёмкости 1, один потребитель, начало на первом UI-событии для правильного
presentation context, отмена/дренирование при shutdown. WorkHistory в Application
содержит согласованную политику DIV-002: отмена целого действия пользователя по
подтверждённым изменениям всех расположений; никакого доступа к WPF/SQL.
Provider переиспользуется через WorkBatchService. Независимые внешние изменения
сохраняются; прочтение не откатывается вместе с расположениями. См.
[контракт истории](features/work-history.md) и [расхождения](legacy-divergences.md).

MessageViewModel (B06.01) использует Channel ёмкости 1 и один consumer на
presentation context. При новом выделении отменяется active read и заменяется
ожидающий; task каждого отброшенного запроса завершается. Revision блокирует
устаревшие результаты даже у неотменяемого adapter. Скрытие отменяет чтение;
shutdown закрывает writer и дожидается consumer. MessageBrowser ограничивает
deadline, SqlMessageReader вызывает legacy read procedure через DataAccess.
Просмотр не меняет прочтение; его отдельный контракт — B06.03. См. [сообщения](features/messages.md).

B06.03 отделяет запрос сообщений от записи отметок. MessageReadService обходит
текущих сотрудников и выбранные документы; SqlMessageReadStore подтверждает
каждую пару отдельной транзакцией DataAccess. Ошибка пары не отменяет предыдущие
commit и не прекращает остальные попытки, явная отмена прекращает обход.
MessageReadViewModel сериализует записи и регистрирует подтверждения в общей
WorkHistory (типизированные work/message entries, общий лимит 50).
Вторая ограниченная очередь хранит последнее выделение и одно отменяемое
ожидание ReadTimeout; это временной бизнес-контракт, не периодический polling.
Сверка сохраняет текущий выбор, обновляет счётчики и удаляет отозванные ветки;
неизвестный исход требует явного refresh без автоматического retry.
См. [B06.03](features/message-read.md).

## Дополнение пользователя09.10.2026 — независимые legacy подключения

Обязателен [контракт подключений](database-connection-requirements.md): отдельная полная строка каждой базы, точные DS_user/DS_doc/DS_person/DS_buh, без наследования/подмены catalog/fallback и без новых имён вместо legacy. Дополнительные ключи только после source inventory. Значения/credentials не публиковать. Новая конфигурация/поставка и business consumers должны соответствовать этому контракту; прежние stand defaults не являются исключением.

## Заставка запуска — требование09.10.2026

[STARTUP-SPLASH-01](features/startup-splash-requirements.md): исходная картинка Архива сразу перед длительной инициализацией; убрать при готовности главного окна. WPF presenter у А, shared startup lifecycle у Б. Не переносить DoEvents/WinForms и не заменять событие готовности таймером.
