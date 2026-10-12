# ADR 0011 — временный MSHTML host с закрытым gate навигации

07.10.2026. A-IE-01. Статус: controlled POC; реальная активация BLOCKED.

12.10.2026: прямое указание пользователя временно снять allow-list/resource
activation restrictions для рабочего **реального удалённого доменного стенда**
заменяет прежний gate в compatibility mode (DIV177). LegacyHost HTTP(S)-навигация
включена; origin enforcement по умолчанию OFF, восстановление через
DOCVIEW_BROWSER_ENFORCE_ORIGINS=true. Это не приёмка native resource isolation.
Ответ LegacyHost — только Document.Cookie/DlgRez/RetVal при закрытии, без
HTTP/JavaScript callback. Cookie-only selector не требует HTTP.sys/порта/URL ACL.
Исходные negative evidence и историческое решение ниже сохранены.

## Решение и измерение

Chromium остаётся основным движком, включая employee/person selectors. Новый
`DocView.Browser.LegacyHost` — отдельный .NET10 Windows x64 WinForms/STA process.
WinForms/COM допустимы только в этом production host; Domain/Application,
Presentation.Core и основной WPF process их не получают. Standalone proof тоже
использует штатный STA/Application.Run в отдельном validation executable.

На Windows 11 Pro 10.0.26200 x64 / .NET10.0.12 WebOC загрузил три synthetic
loopback страницы, выполнил фиксированный JS и завершился нормально. Измеренные
document modes: default doctype 7, X-UA-Compatible IE=8 — 8, IE=11 — 11. Это
результат **RuntimeProof.exe**, не реальной формы и не режима LegacyHost.exe:
в последнем навигация ещё закрыта. Registry writes отсутствуют; UA не используется
как доказательство mode. Режим и auth legacy executable не были измерены.

Managed Navigating отменил чужой iframe, NewWindow отменил popup, но synthetic
negative endpoint получил по одному GET script/CSS/image/XHR. Aggregate completion
страницы с отменённым iframe не наступил за десять секунд. Первый FAILED receipt
сохранён; исправленный proof отделяет жизнеспособность runtime от FAIL политики.

Нельзя открывать реальную страницу при таком результате. Host отвечает на любую
разрешённую Navigate `Blocked/LegacyResourcePolicyUnverified`, на другой origin —
`Blocked/OriginDenied`. Loaded не имитируется. Нет обходного флага, скрытого CEF
fallback, engine sniffing или смены engine при redirect. Callback/listener/DB/save
и selector protocols не расширены; selector bootstrap/reply явно отклоняются.

## Выбор, transport и удаление

Startup composition читает единожды `DOCVIEW_WEB_FORM_ENGINES`: список
`canonical-origin=Chromium|Legacy` через `;`, не более 16 записей/8192 символов.
Эффективное разрешение пересекается с существующим `DOCVIEW_WEB_ALLOWED_ORIGINS`.
Точное scheme/host/port сопоставление; нет wildcard/suffix/страничного executable.
Путь Legacy — доверенный sibling `LegacyBrowserHost/DocView.Browser.LegacyHost.exe`
от существующей установки BrowserHost; отсутствие файла даёт явную ошибку.

Используются существующие NativeBrowserView/OwnedBrowserProcess/BrowserProcessJob
и IPC v1 length-prefixed JSON16KiB. Новых eval/DOM/script команд нет. Сохраняются
общие limits: четыре host slots, job 16 процессов/1GiB, startup 40/command 20/
Show 65/shutdown 5 секунд. Host stdout writer имеет queue 32 и timeout 5 секунд.
COM создаётся, получает события и освобождается на STA. Thread DPI context до
создания native child сопоставляется с проверенным WPF HWND, затем восстанавливается
после Dispose. Process/global DPI не меняется. WinForms TopLevel=false необходим:
одного SetParent в OnHandleCreated оказалось недостаточно. Ready публикуется
только после повторной проверки сохранённого parent/WS_CHILD после Show и
completion фиксированного внутреннего about:blank. Это единственное исключение
Navigating на время инициализации; IPC не разрешает about: или HTTP(S) загрузку.

После миграции форм удалить Legacy mapping, project/reference/copy targets,
compatibility configuration/composition и этот host; Chromium IPC и portable
business contracts сохраняются. Не включать Legacy mapping в production.

## Ограничения и следующий gate

WebOC/WinINet использует пользовательские cookies/cache/auth; process isolation
не гарантирует отдельного профиля, не является sandbox. Общий WinINet store не
очищался. Нет credential UI/storage, ObjectForScripting facade, ShellExecute,
cert/TLS bypass, IE installation, x86 fallback или global zone/OS changes.
В проверенных electronic-form legacy paths фактический window.external API не
найден, поэтому bridge не создан; не объявляем отсутствие APIs во всех страницах.

IInternetSecurityManager/ProcessUrlAction управляет URL actions; его наличие не
доказывает veto каждого HTTP resource request. URLMon namespace replacement для
HTTP(S) не является безопасной небольшой managed-event поправкой: handlers не
цепляются, заменяют existing transport. Не подменяем WinINet/IWA/TLS semantics
непроверенной реализацией. Нужен отдельный доказанный native resource boundary
для redirect/frame/script/CSS/image/XHR/download/scheme paths с negative network
evidence до снятия gate; текущий wrapper его не обеспечивает.

Native HWND airspace и cross-process interactions сохраняются. Проверены 96 DPI,
resize, parent minimize/restore, focus IPC, Close/EOF, malformed frames/parent PID.
120/144+ DPI, реальная keyboard/tab/back navigation, crash/native COM hang,
реальная форма/submit/callbacks/documentMode и IWA/Kerberos/NTLM остаются gates.
Нет утверждённого staging endpoint; productive selectors/URLs не угадываются.

Источники: [Microsoft WebBrowser](https://learn.microsoft.com/en-us/dotnet/desktop/winforms/controls/webbrowser-control-overview),
[SetParent и DPI](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setparent),
[IInternetSecurityManager](https://learn.microsoft.com/en-us/previous-versions/windows/internet-explorer/ie-developer/platform-apis/ms537130(v=vs.85)),
[ProcessUrlAction](https://learn.microsoft.com/ca-es/previous-versions/windows/internet-explorer/ie-developer/platform-apis/ms537136(v=vs.85)),
[RegisterNameSpace](https://learn.microsoft.com/en-us/previous-versions/windows/internet-explorer/ie-developer/platform-apis/aa767759(v=vs.85)).
Фактические результаты и hashes — в [handoff](../features/legacy-ie-adapter/agent-a-handoff.md).
