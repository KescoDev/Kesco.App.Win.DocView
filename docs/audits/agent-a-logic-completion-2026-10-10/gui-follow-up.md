# GUI follow-up — 14/14 checks, unchanged product

По поручению пользователя проведены реальные GUI-прогоны DocView в собственных процессах. Runner source `0757ef1863c58f40c009307789a3933f1e434f61`; product binaries остаются `61934475dd3836a35d1731d73b42c8527730825b`, tree `cf8ed80d49dd969cebeb21cbcea8ef131b435a50`. Все ранее записанные src binary hashes совпадают. Сборка только probe с `BuildProjectReferences=false`; publication и пересборки продукта нет. Build metadata probe остаётся2a05132f, actual source files соответствуют0757ef18; hashes и receipts в [gui-follow-up.json](gui-follow-up.json).

Первый отказ `SetForegroundWindow=false` не установил причину Windows restriction. Проверка текущего сеанса: interactive=true, input desktop доступен и Default. Исправление runner запрашивает `root.SetFocus()` через UIA provider после owned HWND/PID проверки, затем проверяет фактический foreground. ActualReadiness на первом исправленном probe уже прошёл. Никаких `AttachThreadInput`, ALT hacks, SendInput, повышения timeout, global/shared mutex или завершения чужих процессов.

Во время нового independent-window теста произошёл **ошибочный отказ самого теста** `ChildChangedMainPage`: поиск повторяющегося `Preview.PageNumber` среди descendants main UIA tree включал owned child. Контрол главного окна, захваченный до открытия child, показывал2; результат старого descendant lookup и child показывали1. Общий helper теперь требует тот же window ancestor/runtime ID для обычных controls, исключая вложенные owned Window. PID-scoped menu popup lookup сохранён. Финальная регрессия: captured main2, lookup main2, child1. Исходный отказ сохранён, исправление DocView для этого случая не требовалось.

Финальные три сценария прошли последовательно на одном exact probe:

| Сценарий | Checks | Реально проверено |
|---|---:|---|
| ActualReadiness | 4 | Shared read-only/full-access folder transitions; actual grant dialog read/close; Catalog image readiness;96-DPI grid containment; нормальное завершение owner |
| ActualNonFaxWindows | 8 | Owned UIA focus; Workflow Defaults/Cancel; main page2/child page1; lookup не пересекает child boundary; независимые child navigation/thumbnails; main navigation после child close; maximize/restore без изменения страницы; normal owner/child drain |
| ActualNotifications | 2 | Уведомление по UDP loopback, адрес/порт только actual owned PID; dismiss; confirmed Notify OFF; приём второго пакета и normal shutdown |

Это actual compiled apphost/production views с explicit demo fixtures, не прямые calls тестовых handlers. Нет живых SQL writes, внешних сообщений или physical device output; UDP только собственному loopback receiver. ActualNonFaxWindows не запускает существующий fax-specific ActualEntry сценарий. CacheOFF/schemaOFF сохранены. Full suite, benchmark, native domain/device acceptance и новая публикация не выполнялись.

11 build/runtime receipts сохранены с hashes; один первоначальный independent-window regression был controlled failure. Все receipts подтверждают WholeTreeProven/RetainedSubsetProven/PipesDrained и MutexReturned, forced cleanup0. Собственные процессы и окна завершены, guards освобождены. Raw logs/UI records остаются в private TEMP.

Текущий foreground gate закрыт **IMPLEMENTED_SCOPED**. Original native intermittent Shared/cold-worker/Catalog причина остаётся NOT_REPRODUCED; весь DPI/HighContrast/визуальный audit не заявлен. Семь B integration patches не применены; новые Help/F1/ScannerAdd/ResetColumns/fragment/zoom menu routes не проверены кликами до их integration. P1 remainder, P2 stamp administration/imageless scanner и остальные gates базового отчёта сохраняются.

Microsoft sources: [foreground restrictions](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setforegroundwindow), [UIA SetFocus](https://learn.microsoft.com/en-us/dotnet/api/system.windows.automation.automationelement.setfocus), [AttachThreadInput hang risk](https://devblogs.microsoft.com/oldnewthing/20080801-00/?p=21393/). UIA focus success здесь наблюдён фактически; универсальной гарантии для любого RDP-сеанса нет.
