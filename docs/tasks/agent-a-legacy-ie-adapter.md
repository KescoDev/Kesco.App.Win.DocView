# A-IE-01 — временный MSHTML adapter для legacy document web-форм

**А выполняет сейчас в `codex/agent-a-legacy-ie`.** Это исправленная координатором версия пользовательского задания «Вставленный текст(8).txt». Б параллельно исправляет post-merge defects в `codex/agent-b-merge-fixes`; общие файлы разделены ниже. Последнее прямое поручение разрешает новые ветки и эту работу до закрытия MERGE-VAL-02; прежний запрет rotation/ожидание А здесь отменён. Сам FAILED результат не принят.

## Цель и исключения

Добавить удаляемый compatibility adapter `DocView.Browser.LegacyHost` на .NET10/Windows x64 для IE-oriented электронных форм документов. Основной browser engine остаётся CefSharp/Chromium. MSHTML/COM создаются только в отдельном owned process. Domain/Application не приобретают engine/COM/WPF-зависимости. Это временная stand implementation и проверка совместимости, не включение Legacy по умолчанию и не production rollout.

Формы по сведениям пользователя не используют сторонние ActiveX-плагины; Silverlight внутри DocView не используется. Однако системный WebBrowser **сам является ActiveX/COM-контролом**. Поэтому разрешена необходимая COM-интеграция системного WebBrowser внутри LegacyHost, запрещены Silverlight runtime/launcher, сторонние ActiveX add-ons и расширение plugin support «про запас». Нельзя требовать «никакого ActiveX-specific кода» от такого adapter.

Не менять web↔desktop protocol, callback/Gateway/listener, запуск приложения из браузера, DB/save contracts. Employee/Person selector URLs и старый B14 scope остаются вне этого задания. Chromium replacement/WebView2 evaluation не возобновлять. Вся UI-композиция C#, без XAML; WinForms допустим только в LegacyHost, если он нужен для полноценного системного WebBrowser/event surface. Это явное узкое исключение из общего запрета WinForms.

## 1. Аудит перед реализацией

Изучить:
- `src/DocView.Browser.Contracts/Protocol/BrowserProtocol.cs`;
- `src/DocView.Browser.Wpf/Controls/NativeBrowserView.cs`;
- `src/DocView.Infrastructure/Browser/OwnedBrowserProcess.cs`, `BrowserProcessJob.cs`;
- `src/DocView.Browser.Host/Program.cs`, `Hosting/BrowserOwnerWindow.cs`, `RestrictedHandlers.cs`;
- `src/DocView.Presentation.Wpf/ElectronicForms/ElectronicFormDisplay.cs`, `ElectronicFormWorkflowWindow.cs`;
- `src/DocView.Infrastructure/Configuration/WebFormConfiguration.cs`;
- ADR0004, desktop-web-selection, legacy WebControl в read-only исходниках.

В проверенной базе IPC уже имеет Open/Navigate/Resize/Focus/SelectionReply/Close, состояния Starting/Ready/Loaded/Blocked/Failed/Closed, length-prefixed JSON16KiB. **Reload/Stop/TitleChanged отсутствуют**: не считать их обязательными готовыми командами. Переиспользовать bounded IPC/Job/owner lifetime, не дублировать стек. Stop отмены допустим внутри host; расширять общий контракт только при доказанной нужде и с обеими реализациями/совместимостью. Не добавлять общий произвольный ExecuteScript/eval/DOM transport. NativeBrowserView уже получает executable извне; исследовать минимальную подстановку host до переработки abstraction.

Снять фактическую legacy семантику: URL construction/POST/query/cookie expectations, navigation callbacks, document mode, вызовы script/DOM/window.external, popup/modal dependencies, auth/redirects. Не копировать весь WebControl; не придумывать отсутствующие APIs. DOM/COM остаются внутри LegacyHost. В отчёте отделить найденные usages от предположений.

## 2. Runtime proof до большой реализации

Сначала isolated standalone .NET10 Windows x64 process, `[STAThread]`, штатный Dispatcher/Application.Run message loop. Создать WebBrowser, открыть контролируемую HTTP(S) страницу, выполнить известную JS-функцию, получить main-document completion/error, закрыться нормально. Не использовать Application.DoEvents, Thread.Sleep/UI waits/sync-over-async. Зависший COM-вызов отменой Task не прерывается: внешний parent контролирует deadline и owned process tree.

Предпочтительный проект `net10.0-windows`, `RuntimeIdentifier=win-x64`, `UseWPF=true`. Если выбран WinForms-only host, использовать соответствующий `UseWindowsForms=true` и его STA loop; не ставить оба UI frameworks без необходимости. POC top-level окно допустимо как этап доказательства, финальный adapter должен встраиваться в область DocView. Не переходить на x86 без подтверждённой несовместимости конкретной зависимости. Отсутствие page ActiveX само по себе не доказывает x64 runtime viability.

MSHTML/WebOC и отдельное desktop-приложение IE — разные компоненты. Не запускать iexplore.exe, не включать/переустанавливать IE optional features автоматически, не загружать старые browser binaries. Windows10/11/version/build/architecture/.NET/policies фиксировать; недоступный WebOC — точный blocker, не silent fallback на Chromium, WebView2 IE-mode или сторонний emulator. Работу, не зависящую от блокировки, завершить.

## 3. Host/IPC и native embedding

LegacyHost принимает только inherited private stdio и фиксированные bootstrap/commands, без URL/capabilities в CLI/logs. Один процесс на view, общие limits/finite deadlines и OS environment filtering как у действующего host. Проверять parent HWND/PID ownership и повторную attachment/teardown; stdin EOF/owner death должны завершать host. Ready обозначает готовность native control, Loaded — completion текущего main document, а не любого frame. Correlation защищает от поздних load/error прежней navigation. COM events marshaled на один STA; отписка/release на owning thread.

HWND embed выполнять на стороне host, как делает BrowserOwnerWindow, без потенциально зависающих межпроцессных SendMessage/SetParent на UI thread DocView. Window owner и WS_CHILD parent — разные понятия. Проверить window styles/SetParent errors/UI state, physical pixels vs WPF DIP, focus/tab/keyboard/back, resize/minimize/restore. Разные DPI-awareness contexts могут приводить к forced reset поведения child process; согласовать manifests/awareness до HWND creation, не менять глобальный DPI. Фактически доступные96/120/144+ DPI записать, отсутствующие не объявлять PASS. Airspace ограничения документировать; не обещать что отдельный процесс полностью исключает зависания cross-process HWND interactions.

Close: graceful close → finite deadline → terminate только owned job при hang. Обычное закрытие требует actual normal exit; forced cleanup классифицировать отдельно. UI DocView остаётся отзывчивым; никаких общих Process.Kill по имени. Fault/resource isolation **не sandbox** и не защита от произвольного кода с правами пользователя. Старые рекомендации partial-trust AppDomain/CAS неприменимы к .NET10.

## 4. Явный выбор engine и подключение

Default Chromium. Разрешить opt-in Legacy для явно настроенных exact scheme/host/port origins, только electronic document forms. Engine mapping не расширяет existing AllowedOrigins: эффективный доступ — их пересечение. Конфиг invalid/missing LegacyHost даёт явную ошибку, не скрытое переключение engine. Никакого sniff по User-Agent/JS error, wildcard/domain suffix matching и engine switch посреди redirect.

В базе конфигурация читается из env, готового JSON Browser section нет. Следовать существующей схеме либо добавить небольшой типизированный конфиг инфраструктуры, прочитать/валидировать один раз. Host executable выбирается из установленных доверенных путей, не из URL/страницы. Рекомендуемая точка подключения — **ElectronicFormDisplay**: он используется и surface, и electronic form window, принимает executable и origins. Сохранить конструкторную совместимость, передавать типизированную policy/provider по возможности, не разносить Environment reads в Domain/ViewModels. Existing engine-neutral NativeBrowserView использовать и для Legacy, если контракт достаточен.

**DocumentContentSurface.cs и DocumentWindow*.cs принадлежат Б, А их не меняет.** Не менять WebSelectionWindow и selector bootstrap/SelectionReply semantics ради IE. При необходимости конфигурации расширить composition Program.cs/infra config в разрешённых границах без правок B files. Legacy host должен явно отклонять неподдерживаемые selection-команды/bootstrap, а не подтверждать их как выполненные. Общий CEF path сохраняет прежнее поведение.

Build/copy/publish пути LegacyHost учесть минимально: новый csproj, solution registration, ReferenceOutputAssembly=false/host copy в desktop csproj или выделенный targets. Не втаскивать Legacy COM runtime в главный процесс по транзитивным зависимостям. Существующий CEF packaging не удалять; проверять assembly/native load evidence main process. Production deployment не выполнять.

## 5. Document mode

IE7/8/9/10/11 document modes не равны полной эмуляции старого браузера. Получить фактический `document.documentMode` для legacy и нового host, учитывать doctype, X-UA-Compatible header/meta и применимые policies. Не принуждать11001/IE11 или любой режим без причины; UA не доказывает mode.

FEATURE_BROWSER_EMULATION относится к имени executable, **не к URL/окну**. Не менять значение конкурентно для разных форм одного exe и не записывать его для dotnet.exe/DocView.exe/powershell.exe. Предпочесть отсутствие writes при достаточном page mode; если настройка нужна, explicit opt-in setup для собственного `DocView.Browser.LegacyHost.exe` под HKCU, до создания control, с documented value/reason и restore receipt. Не трогать HKLM, policy hives, security zones/общие IE settings. Сохранить тип/старое значение; restore только своего изменения и лишь если текущее значение не изменено другим участником. Это назначение разрешает такую ограниченную HKCU-настройку стендового host при доказанной необходимости, без дополнительной остановки ради рутинного выбора. Конфликт политики — BLOCKED, не обход.

Режим/UA можно читать фиксированным внутренним diagnostic script на разрешённой странице. Raw URL/query/fragment/DOM/title/body в логи не писать; диагностировать engine, safe origin/code, numeric documentMode. Synthetic X-UA-Compatible матрица проверяет механизм, не compatibility реальных форм.

## 6. Navigation, authentication и script bridge

Сохранить existing navigation/resource policy: HTTP(S) exact origins, проверка redirects/main frame/iframes/popups/downloads/custom schemes, no cert/TLS bypass. Внутренний about:blank только для инициализации, не произвольная разрешённая навигация. Test HTML отдавать controlled loopback HTTP, чтобы не включать file:// ради тестов. Не запускать external browser/ShellExecute на запрещённых URL; window.open по умолчанию блокировать, либо реализовать только доказанно нужный owned approved-origin popup отдельно.

**Один managed Navigating event не доказывает resource isolation.** Явно проверить subframes/redirects/scripts/CSS/images/XHR и security manager/URL policy hooks, необходимые для MSHTML. Нельзя объявить CEF-level allowlist сохранённым без negative network tests. Если доступный wrapper не позволяет обеспечить требуемые границы, controlled POC может быть доставлен с BLOCKED реальным включением, без silently ослабленной защиты.

Windows Integrated Authentication зависит от текущего пользователя, zone/policy, server/SPN и WinINet, а не от одного IncludeCredentials флага. Проверить доступный утверждённый staging endpoint: actual auth vs401/login prompt; отдельно указать известный Kerberos/NTLM, не выводить токены. Не добавлять credential UI/storage, DB credentials, SPN/zone/OS policy changes. Весь env не наследовать: сохранить минимально необходимые OS/IWA условия, не секреты приложения.

WebOC/WinINet cookies/cache/auth могут быть общими для пользователя; отдельный process и CEF-style host folder **не гарантируют отдельный cookie/profile store**. Не удалять общий WinINet cache/cookies и не обещать auth isolation без измерения. Указать это в ADR и test findings.

`window.external` только если найден фактический legacy API: минимальный explicit COM facade, whitelist methods, bounded validated values, no filesystem/process/DB/reflection/general object graph. Проверка top-level URL сама по себе не доказывает origin вызывающего iframe/script; если caller provenance не обеспечена, bridge не выдаёт полномочий и не включается для таких страниц. Не переносить CEF.PostMessage-origin assumptions автоматически в MSHTML. Если bridge не нужен, не создавать.

## 7. Проверки, данные и реальная форма

Сначала runtime proof, затем вся необходимая реализация, затем meaningful contract/lifecycle tests и focused GUI. Проверить explicit engine/default/unknown values, origin intersection, malformed/oversize/unknown IPC, stale completion, no direct MSHTML main-process load, normal/owner-close/cancel/hang/crash/EOF, resize/focus/tab, negative redirects/frames/resources/popups/schemes и Chromium regression. Не размножать дублирующие tests ради числа. Full suite не запускать после каждого шага; один финальный relevant build/browser suite, full лишь при широком подтверждённом contract impact.

Два независимых статуса: **implemented + synthetic validated** и **real legacy compatibility validated**. Реальная форма на доступном разрешённом staging/тестовом endpoint приоритетна после POC; проверить JS, ввод/submit и callbacks по реальному сценарию, необходимые auth/document mode. Production-specific selector URL не угадывать. Наличие production URL/сеть не является разрешением менять продуктивные документы; неизвестные write/side effects не выполнять. Если нет утверждённой реальной формы/IWA-стенда, завершить synthetic implementation и явно сохранить REAL_FORM/IWA BLOCKED, не называть задачу production-ready.

А и Б не занимают общий interactive Windows/SQL/archive стенд одновременно. Б приоритетно завершает corrections/mandatory gates, А в это время работает над source/isolated non-shared tests. GUI использовать отдельный `tools/validation/legacy-ie/**` supervisor с borrowed/read-only pinned guard Б, не менять его shared files. Изолированный loopback fixture не даёт права обходить общий lease для общего desktop. После изменения guard Б использовать только принятую координатором версию. Preflight/actual own exits/deadlines/fixture preservation сохраняются; при BLOCKED не повторять неизменный отказ. Никаких schema/column checks, DDL/reseed/production/archive cleanup.

## 8. Ownership и доставка

А владеет:
- new `src/DocView.Browser.LegacyHost/**`;
- `src/DocView.Browser.Contracts/**`, `src/DocView.Browser.Wpf/**`, `src/DocView.Infrastructure/Browser/**` — только минимальные engine-neutral changes;
- `src/DocView.Infrastructure/Configuration/WebFormConfiguration.cs` и new browser compatibility configuration files;
- `src/DocView.Presentation.Wpf/ElectronicForms/ElectronicFormDisplay.cs`, `ElectronicFormWorkflowWindow.cs`, composition `Program.cs`, desktop csproj и solution — только browser wiring/build;
- existing Chromium host read-only; минимальный backward-compatible support общей команды в `src/DocView.Browser.Host/**` только если нужна contract extension, без Legacy-specific implementation;
- new `tests/DocView.Tests/LegacyBrowser*Tests.cs`, существующие browser/WebFormConfiguration tests по фактическим paths; не трогать tests Б;
- `tools/validation/legacy-ie/**`, `docs/features/legacy-ie-adapter/**`, новый ADR с первым свободным номером, browser README и небольшой ADR0004 addendum со ссылкой, не переписывая историческое решение;
- минимальный new targets/build dependency для host; global schema/packaging/runtime defaults не менять.

B-reserved paths из MERGE-FIX-B-01 (DocumentWindow, DocumentContentSurface, ThumbnailLane, DocumentWindowViewModel, PreviewViewModel, OwnedWindow helpers, associated tests, post-merge/workspace/ui-parity guards) для А read-only. B не меняет browser roots/Program.cs/projects/solution. Public disposal contract поверхности между A/B не менять; если необходим cross-scope API change — proposed diff координатору, независимую часть продолжить.

Сохранить read-only legacy checkout, local/untracked work и browser experiments из истории. Не импортировать старые experiments в product без отдельного анализа. Обычный push **только `HEAD:refs/heads/codex/agent-a-legacy-ie`**, не создавать прежнюю удаляемую ветку. Задание включает самостоятельные implementation/targeted checks/commit/push/handoff без остановок после подшагов; результат либо выполненный scope, либо конкретный технический blocker.

Handoff `docs/features/legacy-ie-adapter/agent-a-handoff.md` + `receipt.json`: tested source/tree/tool/binary hashes, architecture/files, engine startup/selection, actual runtime/mode/auth/real-page results, first failures, own exits, registry setup/restore, policy/WinINet limitations, Chromium regression, remaining temporary-use gates. Без raw URLs/cookies/credentials/private pages/screenshots в Git. ADR/README должны объяснять удаление adapter после миграции форм. Координатор review/integration; А не push в integration/main/ветку Б.
## Проверенные первичные источники

- Microsoft, WebBrowser (.NET10/WPF): https://learn.microsoft.com/en-us/dotnet/api/system.windows.controls.webbrowser?view=windowsdesktop-10.0
- Microsoft, WinForms WebBrowser: https://learn.microsoft.com/en-us/dotnet/desktop/winforms/controls/webbrowser-control-overview
- Microsoft, FEATURE_BROWSER_EMULATION: https://learn.microsoft.com/en-us/previous-versions/windows/internet-explorer/ie-developer/general-info/ee330730(v=vs.85)
- Microsoft, межпроцессный SetParent/DPI: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setparent
- Microsoft, MSHTML после retirement IE desktop: https://blogs.windows.com/windowsexperience/2022/06/15/internet-explorer-11-has-retired-and-is-officially-out-of-support-what-you-need-to-know/
- Microsoft, CAS не поддерживается современным .NET: https://learn.microsoft.com/en-us/dotnet/fundamentals/syslib-diagnostics/syslib0003

Ссылки сверены координатором 07.10.2026. Системная поддержка API не доказывает совместимость конкретного enterprise image/policy или реальной формы; это проверяется runtime evidence.
