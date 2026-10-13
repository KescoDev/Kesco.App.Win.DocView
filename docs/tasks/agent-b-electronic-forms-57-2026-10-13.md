# Б57-05…07 — электронные формы: действия, исчезновение и legacy URL
Поручение пользователя13.10.2026 11:58 МСК. **ACTIVE**, исполнитель Б в **codex/agent-b-pdf-navigation-sql-57-2026-10-13**. Дополнение к B57-01…04, не отменяет их. [План57](parallel-scanner-pdf-sql-57-2026-10-13.md).
Новые пользовательские симптомы имеют приоритет над старым scoped fixture PASS. Сначала исправления функциональности B57-01/04/05…07 и PDF B57-02, затем расширение остаточного SQL аудита. Публиковать независимые checkpoints, не откладывать готовый fix до всего пакета.

## B57-05 — на формах без SignalR не работают действия
Есть видимые кнопки/ссылки/другие активные элементы, но нажатия не дают результата. Установить, получает ли элемент ввод и вызывает ли ожидаемую legacy операцию:
- actual mouse/keyboard focus/hit-test в embedded native HWND; WPF overlay/IsEnabled/transparent layer/ошибочно сохранённый busy state;
- DOM click/submit/onclick, загрузка JS/resources, engine document mode/compatibility, script error;
- navigation handlers, allowed navigation, target/frame, postback/form submit, popup/new-window/cookie return paths ровно по используемому legacy сценарию;
- разграничить «обработчик не вызван», «вызван и упал», «запрос заблокирован», «результат получен, но не показан».
Не считать javascript onload или программный DOM .click достаточным доказательством работоспособности пользовательского ввода. Проверить настоящее пользовательское нажатие в actual embedded control при доступной среде; scripted/routed checks отдельно.
Сверить legacy WebControl/DocControl и actual form script expectations. Восстановить нужное поведение без отключения всех navigation/cookie/origin ограничений, без глобального разрешения произвольных действий. Не отключать JS/не подменять форму картинкой для обхода проблемы.
Если действие открывает новый контекст, воспроизвести именно legacy routing/focus/ownership, не навязывать внешний браузер всем ссылкам. Не внедрять новый JS↔native bridge вместо существующего cookie/protocol контракта.

## B57-06 — SignalR форма появляется и примерно через секунду исчезает
Пользователь предполагает связь с запуском постоянного соединения после загрузки. **Это гипотеза, не установленная причина.**
Сохранить последовательность фактических событий от main load до исчезновения и определить, что произошло:
- view collapsed/unloaded/variant selection/context refresh или dispose вызывающей WPF стороны;
- native WindowClosing/WM_CLOSE/window.close, navigation away/redirect/top-frame/sub-frame error;
- host process exit с кодом, crash/IPC EOF, caller cancellation, ownership/lifetime dispose;
- ошибочная классификация SignalR connect/reconnect/transport change как завершения/ошибки всей формы, неверный deadline/admission token после Loaded.
В логах должны различаться инициатор и следствие: кто запросил Close/Cancel/Dispose, navigation/session/process IDs, current selected document/variant, loading/loaded/closing states и actual exit status. EOF сам по себе не доказывает причину. Сопоставить время SignalR handshake с lifecycle, но совпадение времени не равно причинной связи.
Форма после основной загрузки остаётся показанной и интерактивной, пока пользователь не сменил контекст/не закрыл её явно по существующему сценарию. Самостоятельное SignalR соединение/heartbeat/reconnect не выгружает browser, не завершает page lifetime и не включает cursor ожидания.
Не ожидать network-idle для Loaded: постоянное соединение нормально остаётся открытым. Не отключать SignalR и не держать форму фиктивно busy бесконечно. Ограничения основной загрузки, явная отмена и корректный drain сохраняются.
Проверить транспорт реально используемой legacy версии: WebSocket и fallback SSE/long-polling по доступности, failure/reconnect/offline→recovery, server close. Не менять сервер/версию SignalR ради клиентского обхода. Background connection failure не должна молча уничтожать весь view.
Старый A50 fixture с двумя WebSocket connections/32s idle доказывает только тот fixture/package. Новый реальный симптом не закрывается ссылкой на него; сравнить source/build/runtime/browser engine identities.

## B57-07 — GET URL и параметры полностью как в legacy
Требование пользователя строгое: параметры, добавляемые перед GET, должны полностью соответствовать legacy.
- Найти исходные legacy места формирования URL для electronic form в главном и отдельном окне/просмотре/поддерживаемых режимах. Legacy read-only baseline cda8bc4eb27e7c72189ed40781b1d10cbebf1537 и pinned submodule paths; фактические параметр names/values извлекать из источника, не угадывать.
- Сравнить с ElectronicFormNavigationService/IElectronicFormNavigationPolicy, Infrastructure/ElectronicForms/ElectronicFormNavigationPolicy, caller context flags и реальным navigate request native host. Правильный URL на service boundary недостаточен, если host его меняет.
- Таблица: имя/регистр параметра, источник значения, тип/формат, условие добавления/пропуска, empty/null, boolean/numeric/culture/GUID/date representations, кодирование/escaping. Проверить сохранение исходного query шаблона ТипыДокументов.URL, ?, &, fragment, уже существующие keys/дубли/ordering в том объёме, как legacy их реально формирует.
- Удалить самовольно добавленные современные flags/параметры, восстановить пропущенные/изменённые. Не приписывать неизвестный параметр SignalR как доказанную причину. Не расширять условие отправки/значение ради «удобства»; сохранить точный legacy wire contract.
- Пустой Type URL и fallback address: проверить исходный selection rule отдельно; не перезаписывать данные в таблице и не менять server-side form code.
- Fixtures проверяют фактический initial GET query на локальном контролируемом endpoint для одинаковых входов legacy/new. Если есть deliberate existing approved divergence — назвать exact evidence; это поручение на полное соответствие URL заменяет прежнюю необоснованную подмену.
- Авторизация исходного источника данных и policy host остаются; не обращаться к произвольным страницам автоматически ради URL parity. Секретные/пользовательские URL/значения не коммитить; synthetic values для отчёта и regression.

## Диагностика
Использовать общий existing sink/OperationId. Проверить фактический JSONL, а не наличие Log вызова: click/input receipt при возможности, page script errors, main navigation/start/loaded/error, relevant resource failures, selected variant/state, requested vs actual host close/cancel/exit и причина disposal.
Где engine не даёт stack/line/network/SignalR events — отмечать unavailable, не выдумывать. Не маскировать отсутствие наблюдаемости aggregate «load failed». Correlation не должна теряться между WPF/IPC/native host.
Обычная --console показывает исходные данные по действующей raw policy; file/export/Git protections прежние. Не менять фильтры пользователя/ретенцию/SQL120 ради диагностики. No new unrestricted script injection bridge.

## Владение без параллельной правки одних файлов
Б получает:
- src/DocView.Application/ElectronicForms/**, src/DocView.Infrastructure/ElectronicForms/**, src/DocView.Infrastructure/Browser/**;
- src/DocView.Presentation.Core/ElectronicForms/** и необходимые своих PreviewViewModel state paths;
- src/DocView.Browser.Contracts/**, src/DocView.Browser.Wpf/**, src/DocView.Browser.LegacyHost/**, src/DocView.Browser.Host/** — browser behaviour/native lifetime/input/protocol;
- src/DocView.Presentation.Wpf/ElectronicForms/** КРОМЕ **NativeBrowserWaitProjection.cs** и **DesktopPageLoadObservation.cs**, которые остаются А для panel cursor;
- ElectronicForms SQL readers и существующий SqlDocumentContentReader.ReadForm по своему content ownership, только причинно нужные read/query mapping правки без смены SQL server contracts.
А сохраняет MainWindow/** (включая MainWindow.ElectronicForms.cs), Content/DocumentContentSurface*, shared Program/startup/composition, window/tray lifecycle/icons, DatabaseWaitCursor/Activity routing, NativeBrowserWaitProjection.cs/DesktopPageLoadObservation.cs. Новые task не дают Б право менять A UI files напрямую.
**Конфликт native hooks разрешён по physical file:** LegacyCookieBrowser.cs/LegacyOwnerWindow.cs/BrowserOwnerWindow.cs/NativeBrowserView.cs и NativeWaitDisplayHandler.cs — Б. А передаёт туда нужные icon/panel-cursor изменения как точный handoff, применяет Б. Б сохраняет existing SetDesktopWait API/notification contract совместимым; A projection переходит к local panel semantics. При изменении browser protocol — совместимый DTO/handoff, все binaries одной сборки; не заставлять А править те же native files.
Browser csproj shared asset/build edits через А либо точный ownership handoff; проектные файлы не редактировать вдвоём. Независимые fixes продолжать, не ждать всю чужую ветку.

## Приёмка/сдача
- Форма без SignalR: actual button и ссылка выполняют ожидаемое действие после Loaded; mouse и keyboard activation, scripts/resources без скрытых ошибок.
- Форма с SignalR: main Loaded → connection established → действия формы → idle с несколькими heartbeat/reconnect; форма остаётся visible/interactive, cursor после main load обычный. Время наблюдения выбирать по transport heartbeat, конечный supervisor; не Full/soak.
- Ошибки загрузки, script error, server connection refusal, caller cancel/source switch, legitimate close и unexpected process exit различимы в логах и UI.
- Main/separate host paths и exact initial GET parity; current legacy engine обязательный, alternate engine regression только затронутого contract. Old binaries не подмешивать.
- Реальная проблемная форма при доступности без production mutations; иначе собственный faithful local fixture и честный REAL_NOT_VERIFIED. Не блокировать доступные source fixes ожиданием production доступа, но не закрывать реальные incidents fixture успехом.
В общий docs/audits/agent-b-pdf-navigation-sql-57-2026-10-13/report.md/json добавить B57-05/06/07 раздельно, exact root cause/evidence or UNKNOWN, URL mapping table с legacy source refs, runtime identity/tests/handoffs/unavailable fields.
Default browser/Managed/cacheOFF, timeout120/frozen deadline, protected host запрет, факсы pause и прочие правила57 сохранены. Push только в текущую ветку Б, после отчёта review.
