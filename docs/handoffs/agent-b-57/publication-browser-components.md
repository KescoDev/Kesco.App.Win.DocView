# PUB-COMPOSITION-01 — browser handoff А

Уточнение координатора `6e7efc2e` принято Б. Это не команда публиковать дистрибутив. Общие publish/build/csproj и выбор состава у А; Б их не менял.

- `BrowserHost` — полный отдельный output `DocView.Browser.Host`, включая CEF native/runtime/resources/locales и managed зависимости. Не смешивать с legacy host и не копировать только EXE.
- `LegacyBrowserHost` — полный отдельный output `DocView.Browser.LegacyHost` с `DocView.Browser.Contracts`, .deps.json/.runtimeconfig.json и managed dependencies. MSHTML/COM предоставляются Windows; этот пакет не содержит CEF и не заменяет его. B57 native popup остаётся внутри этого процесса, нового EXE нет.
- Оба процесса и main должны быть одной сборки browser contracts. WPF `NativeBrowserView.TabIntoCore` отправляет существующий Focus, новый protocol message не добавлен. NewWindow3/ppDisp является внутренним native механизмом LegacyHost.
- При исключении одного engine его нельзя выбирать через `DOCVIEW_WEB_FORM_ENGINES`, web selector/native-dialog маршруты или silent fallback. Проверять отсутствие выбранного host до начала навигации и выдавать понятную недоступность. Не переписывать страницу под другой engine автоматически.
- Без Runtime собрать **каждый** выбранный .NET процесс framework-dependent для системного .NET 10 Desktop Runtime x64; исключить app-relative поиск отсутствующей Runtime, проверить запуск main/selected helpers. Б не менял browser csproj и существующий private-runtime контракт.
- BrowserHost, LegacyBrowserHost, Runtime, deployment — четыре независимых решения пользователя перед конечной поставкой. Текущие proof builds не являются такой поставкой и не определяют её состав.

Проверено здесь: LegacyHost/MSHTML и WPF native embedding, обе TIFF конфигурации imaging dependency; CEF runtime и framework-dependent дистрибутив без private Runtime **NOT_RUN**. A-owned icon/panel-cursor hooks в native файлы Б передавать отдельным точным patch; в этой ветке такого handoff не поступало.
