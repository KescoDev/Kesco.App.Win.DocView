# B50 → A50: точные общие стыки

Общий DatabaseActivity/DatabaseWaitCursor передан Б revision50. Б не изменяет Program.Startup.cs, MainWindow.cs, browser/form/child lifetime и ArchiveWorkspaceViewModel.cs. Здесь предварительный additive контракт перед изменением cursor adapter; moving A ref не импортируется.

## Общий wait arbiter — additive API

Сохраняются `new DatabaseWaitCursor(application.Dispatcher)`, `DatabaseActivity.EnterAsync()`/`Observe(Func<bool,Task>)` и `IDisposable` scopes. Новое `DatabaseActivity.ObserveChanges(Func<DatabaseActivityChange,Task>)` сообщает ScopeId/Version/Entering/ActiveCount и тоже подтверждает entry до SQL. Счётчик не сбрасывается вручную.

Cursor coordinator общий на dispatcher, несколько adapters не захватывают Wait друг друга. До фактического drain DB/page владельцев dispose одного adapter не снимает чужое ожидание. А не присваивает Mouse.OverrideCursor независимо.

Для page loading А: `await DatabaseWaitCursor.EnterPageLoadingAsync(dispatcher)` → `IDisposable`; держать от начала собственной реальной загрузки до её Loaded/failure/cancel+drain/close. Dispose идемпотентен; изменения курсора делает dispatcher, не caller. PageCount отдельный от ActiveCount БД. Idle SignalR/WebSocket connection не входит ни в этот scope, ни в DB count. Обёртка окна не обязана создавать второй глобальный adapter.

## Exact startup logger request — INTEGRATION_PENDING, владелец А

В Program.Startup.cs adapter уже создаётся в RunInteractive до регистрации logging. После создания общего ILoggerFactory в StartAsync и до долгих DB шагов:

```csharp
databaseWaitCursor.AttachLogger(logging.CreateLogger<DatabaseWaitCursor>());
```

Перед disposal borrowed logging/sink в общем startup finally:

```csharp
databaseWaitCursor.AttachLogger(null);
```

API внутренний в общей WPF assembly; дополнительный resolver/logger/глобальный cursor writer не нужен. Событие 2390 DesktopWaitOwnership содержит OwnerId/ScopeId/Reason/Version, DB/page/adapter counts, owned/previous/actual. Б проверяет payload через собственный actual GUI probe с common logger. Без этого exact подключения production cursor logging остаётся INTEGRATION_PENDING; сам старый constructor продолжает выполнять wait contract.

Found grid wiring request будет добавлен сюда только при доказанной необходимости; MainWindow.cs Б не правит. Protected host/SQL запросы/права/другие A-owned файлы сохраняются.
