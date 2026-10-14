# B60 SignalR — исследование и диагностический checkpoint

14.10.2026. Ветка `codex/agent-b-60-2026-10-14`, исходная база `7b719d3683c1cc0ccf42d8e7f5c2c042177b4a8c`, product base `6e94865cfe9d7f8b95b262accd830cb07e136969`. **B60-02 OPEN. Это промежуточное исследование, не итоговая сдача B60 и не исправление production-инцидента.** B60-01 menus этим checkpoint не проверен.

## Установленные факты

- В исходном R59-03 после Loaded, about:blank и `signalr/connect?transport=foreverFrame&clientProtocol=2.1` завершается LegacyHost: CloseRequested=false, exit `0x8013150A`. Первое подтверждённое нарушение — unexpected process exit; последующий EOF не доказывает первоначальную ошибку IPC. Точный throwing call отсутствует в доступном triage.
- [Microsoft SecurityException](https://learn.microsoft.com/en-us/dotnet/api/system.security.securityexception?view=net-10.0) подтверждает соответствие HRESULT `0x8013150A` / COR_E_SECURITY. Сам exit code не устанавливает throwing call, тип первоначального исключения или виновность SignalR.
- [Исходник classic SignalR foreverFrame](https://github.com/SignalR/SignalR/blob/main/src/Microsoft.AspNet.SignalR.JS/jquery.signalR.transports.foreverFrame.js): скрытый iframe добавляется до назначения src; reconnect меняет src существующего iframe; stop удаляет его; предусмотрена очистка дочерних элементов iframe после порога сообщений. Для IE <=8 предусмотрено периодическое создание/удаление дополнительного iframe. Это обычная работа транспорта, не закрытие desktop-формы. Проверенный upstream main не устанавливает точную версию клиентского JS production-страницы.
- Fixture59 моделировал поток и reconnect через новый iframe, но не весь жизненный цикл реального клиента, очистку после порога сообщений и documentMode-dependent путь. Его PASS недостаточен для закрытия R59-03.
- [WinForms v10 WebBrowser.Document](https://github.com/dotnet/winforms/blob/v10.0.0/src/System.Windows.Forms/System/Windows/Forms/Controls/WebBrowser/WebBrowser.cs) получает DOM через COM с ThrowOnFailure. Наши AttachScriptDiagnostics/AttachInputDiagnostics обращаются к DOM и переподписывают HtmlWindow events. Это кандидат для проверки стеком, **не доказанная причина**. Исторические объяснения про CAS/full-trust .NET Framework нельзя автоматически переносить на .NET10.

## Узкое изменение диагностики

Добавлен FirstChanceException observer только для HRESULT исходного инцидента, максимум одна запись на host process. Он записывает managed thread ID, exception chain и дополнительный стек в точке наблюдения. Лимит устанавливается перед записью, предотвращая рекурсивное логирование. Ничего не подавляет и не меняет обработку исключения.

По [документации FirstChanceException](https://learn.microsoft.com/en-us/dotnet/api/system.appdomain.firstchanceexception?view=net-10.0), событие приходит до поиска managed обработчика. Это позволяет сохранить evidence даже если исключение впоследствии перехвачено либо прошло через COM boundary. Stage явно называется `FirstChanceSecurityObserved_NotNecessarilyFatal`: наблюдение не означает падения. Используется существующий durable writer59 и его существующие ограничения/редактирование текста; нового маскирования не добавлено. Новые сборки не подменяют уже опубликованную поставку.

## Проверки этого checkpoint

- `dotnet build src/DocView.Browser.LegacyHost/DocView.Browser.LegacyHost.csproj -c Release -p:DocViewTiffBackend=Managed -v quiet`: PASS, 0 errors, 7 warnings существующих файлов.
- `dotnet run --project tools/validation/signalr-60/SecurityProbe/SecurityProbe60.csproj -c Release -p:DocViewTiffBackend=Managed -- artifacts/signalr-60/security-observation-1`: PASS. Десять намеренно перехваченных synthetic SecurityException дают ровно одну запись со стеком throw-site; unrelated exception не записан. Это проверка диагностики, не воспроизведение production.
- Старый `tools/validation/ui-forms-59/FatalProbe/FatalProbe59.csproj`, output `artifacts/signalr-60/fatal-regression-1`: PASS; durable record при сломанном stderr, inner stack/HRESULT и прежнее редактирование секретов сохранены.
- Focused filter `FullyQualifiedName~LegacyBrowserConfigurationTests|FullyQualifiedName~Ui59WebLinkTests|FullyQualifiedName~ElectronicForm`: default environment 91 PASS / 11 FAIL (ожидаемые тестами origin-denial исключения не возникают при выключенном enforcement). Повтор в отдельном процессе с `DOCVIEW_BROWSER_ENFORCE_ORIGINS=true`: **102 PASS / 0 FAIL**. Переменная задана только тестовому процессу, настройки приложения не изменены. Логи: `artifacts/signalr-60/focused-tests.txt`, `incident48-details.txt`, `strict-focused-tests.txt`.
- GUI, production URL/auth, actual transports, Chromium comparison: NOT_RUN в этом checkpoint. Свежий fatal лог не найден в проверенных publish/artifacts, sibling docView и Downloads; подходящих Application events1026/1000 также не получено. Это не доказывает отсутствие логов в другой папке. Пользователю задан вопрос о локальном пути.

## Следующее необходимое evidence

Нужны свежие parent JSONL и `logs/<UTC-date>/legacy-host-<invocation>/*.json` того же исчезновения, источник сборки и PID. Сопоставить Loaded → first-chance/fatal → process exit → parent dispose по времени/navigation ID. Если в опубликованной59 диагностике уже есть стек, новая сборка для первичного разбора не требуется.

Затем проверить фактические documentMode/X-UA-Compatible и executable-specific emulation, точную версию/transport клиента; воспроизвести первый throwing/hide/close путь на конечном стендовом сценарии. Исправлять подтверждённый участок с failing-before regression. Без этого нельзя объявлять победу над SignalR, подменять backend, отключать guards либо скрывать падение удержанием старого кадра.
