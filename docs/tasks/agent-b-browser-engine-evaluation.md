# Agent B — WEB-EVAL-01: уменьшение browser payload и проверка альтернатив CEF

Дата: 06.10.2026. Ветка: `audit/codex-agent-b-b14-output`.
Основание: пользователь сообщил о libcef почти 400 МБ против прежнего DocView около
55 МБ и попросил рассмотреть альтернативу либо WebView2 при отключении телеметрии.
Ориентир объёма: 6–8 часов полезной работы, не обязательная задержка по часам.

## Назначение и статус

B14.03-C1 уже принят на `25dc81831cf1a670d4563da38574d349ee3b102a`.
B14 integration hold сохраняется. **Этот task активирует независимое исследование
и изолированный прототип WEB-EVAL-01**, а не B14 integration.
Он заменяет требование полного простоя из старого gate только в whitelist ниже.
Старый ADR 0004 разрешено пересмотреть в исследовании по новому запросу пользователя;
production engine, ADR и общий DIV в этой задаче не менять.

Исходный B HEAD перед назначением: `a3ab6145f55707af61c564f5ec096527e3ee6609`.
A HEAD при координации: `39a7770b43dedf6590a831acd3b094f4eaa0b55b`.
Agent A занят B14-IG2 provider primitives. Не импортировать ветку A.

## Исключительный whitelist исполнителя

- `docs/features/browser-engine-evaluation/`: анализ, измерения, candidate ADR,
  plan, validation, handoff.
- `experiments/browser-engine-evaluation/`: изолированные C# projects, fixtures,
  тесты, PowerShell scripts, README, точные notices для зависимостей прототипа.

Разрешены новые project/package references ТОЛЬКО в этих experimental projects,
с зафиксированными версиями. Собирать по явному пути проекта, без включения в
общий solution. Существующие чистые Browser.Contracts можно читать/ссылать из
прототипа без изменения. Не тащить CEF транзитивно в WebView2 измерение.
Тестовые packages и Microsoft.Web.WebView2 SDK разрешены для этого исследования;
условия Runtime отдельно исследовать, production распространение не утверждено.
SDK restore не даёт разрешения менять machine policies или устанавливать Runtime.

Всё вне двух roots read-only: production src/tests/tools, solution, общие
Directory.Build.*, package files, licenses, AGENTS, tasks, START-HERE/state,
DIV/progress/ADR, B13 и семь B14 roots. A не меняет эти два новых roots.
Нет SQL/DDL/schema checks, production URLs/документов, deployment на рабочие ПК,
изменений firewall/registry/GPO, force-push или межветочного merge.

## 1. Source-backed требования и baseline (около 1–1.5 ч)

Прочитать AGENTS и актуальные branch workflow/START-HERE/state. Проверить git status,
не затронуть чужую работу. До кода сохранить `implementation-plan.md`.

Исследовать:
- `docs/adr/0004-chromium-adapter.md`;
- `docs/integrations/desktop-web-selection.md`;
- `src/DocView.Browser.Contracts/Protocol/BrowserProtocol.cs`;
- `src/DocView.Browser.Host/Hosting/BrowserOwnerWindow.cs`, RestrictedHandlers,
  Program, host csproj; `src/DocView.Browser.Wpf/`;
- `src/DocView.Infrastructure/Browser/`, реальные electronic-form пути B10/B13;
- legacy WebControl и реальные вызывающие цепочки в доступном read-only legacy;
- `docs/deployment-stand.md`, ADR 0010 и publish script (read-only).

Составить `requirements-and-baseline.md`: какие функции реально требуются
electronic web-form documents, а какие относятся только к person/employee selectors.
Не смешивать простое HTML отображение и интерактивные формы. Проверить наличие
JS/DOM, AJAX/fetch, POST/postback, cookies/session, auth/SSO, redirects, frames,
CSS, save/validation, keyboard/DPI, callback bridge. Каждый вывод — файл/метод/SHA;
неизвестное пометить UNKNOWN, недоступные production URLs не угадывать.

Установленный факт: текущий host включает JavaScript и CefSharp.PostMessage.
Один этот факт не доказывает требования всех production форм, но исключает
безусловное объявление HTML-only renderer полной заменой.

Снять inventory доступной публикации: relative path, bytes, category, aggregate
checksum. Отдельно CEF, .NET/WindowsDesktop Runtime, managed app, imaging/native,
resources/locales/symbols. Не удалять native assets ради красивой цифры.
Отчёт baseline от 05.10: 652454913 bytes (~622 MiB), ZIP 266.1 MiB, shared private
.NET Runtime. Это опубликованный отчёт, не новое измерение. 55 МБ legacy и почти
400 МБ libcef — данные пользователя, проверить независимо при доступном artifact.
Не обещать возврат к 55 МБ одним удалением CEF.

## 2. Decision matrix и privacy gate (около 1–1.5 ч)

В `options-and-privacy.md` сравнить:
1. WebView2 Evergreen: маленький app payload + отдельный общий Runtime на ПК.
2. WebView2 Fixed Version: собственный большой Runtime; размер сам не исчезает.
3. HTML Renderer / litehtml: только если фактические требования допускают
   ограниченный HTML/CSS без полноценного browser/JS/DOM contract.
4. Текущий CEF как отдельно устанавливаемая versioned dependency, повторно
   используемая обновлениями DocView: сохраняет initial footprint, уменьшает
   повторную сетевую раздачу. В этой задаче только схема/измерения, без loader wiring.
Другие engines включать только при проверяемой выгоде; MSHTML не объявлять
долгосрочным модернизированным решением только из-за нулевого app payload.

Для каждого: actual supported features, WPF/.NET10, будущая переносимость,
initial install bytes, steady-state update bytes, on-disk size, ZIP, memory,
update responsibility, license SDK/runtime, privacy, blockers, confidence.
WebView2 Windows adapter не считать кроссплатформенным движком для Avalonia.

По официальным документам Microsoft на дату назначения:
- WebView2 имеет optional И required diagnostic data.
- Windows Diagnostics & feedback управляет optional; overall collection не
  отключается полностью из приложения.
- `IsCustomCrashReportingEnabled = true` прекращает штатную отправку crash data
  в Microsoft; локальные dumps требуют отдельного retention/cleanup.
- `IsReputationCheckingRequired = false` отключает SmartScreen, а не всю
  диагностику; учитывать общий user-data folder и снижение защиты.
- Edge browser policies не равны WebView2 policies. Не обещать, что
  MetricsReportingEnabled=0 для Edge отключит всё в WebView2.
- Дополнительно исследовать WebView2-specific ECS policy и documented API
  выбранной версии. Отключение experiments не означает отключение telemetry.
- Browser args типа disable-background-networking, InPrivate, request filters
  и отсутствие запросов в одном trace НЕ доказательство zero telemetry.
- Сетевое запрещение отправки не равно отключению сбора. Updates и служебный
  трафик отделять от telemetry, не отключать обновления как способ «privacy».

**Если требуется полное отключение сбора/отправки только настройками приложения,
WebView2 сейчас не считать прошедшим этот gate.** Исследование/прототип можно
завершить, но финальная рекомендация должна явно сохранить этот blocker.
Не объявлять условие пользователя ослабленным или уже согласованным.

Sources (прочитать актуальные первоисточники, фиксировать версии и дату):
- https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/data-privacy
- https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution
- https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/evergreen-vs-fixed-version
- https://learn.microsoft.com/en-us/deployedge/webview2-enterprise
- https://learn.microsoft.com/en-us/deployedge/microsoft-edge-webview-policies
- https://github.com/litehtml/litehtml
- https://github.com/ArthurHub/HTML-Renderer

## 3. Изолированный runnable prototype (около 2–3 ч)

Создать небольшой собственный DocView evaluation harness в experimental root,
.NET10 WPF с визуалом C#, без XAML/WinForms и без production composition changes.
Цель — проверить WebView2 adapter shape и размер, не переписать браузер целиком.

WebView2 SDK pin, Evergreen detection, отдельный локальный user-data folder
только этого эксперимента. Runtime не класть в app payload; не использовать
Edge Stable executable как production runtime. При отсутствии Runtime — конечный
Unavailable result без автозагрузки/установки. Build/measure и остальные этапы
продолжить; runtime tests пометить BLOCKED.

Запуск Runtime — отдельная явная команда probe; не из build/test по умолчанию.
Использовать только синтетическую loopback fixture, без профиля реального
пользователя, Windows SSO/личных cookies или настоящих документов/credentials.
Поддерживаемые privacy options применять до первой содержательной навигации;
custom crash reporting включить до создания environment. SmartScreen-off вариант
допустим только в изолированном local-fixture эксперименте, не production default.
Не менять настройки Windows/GPO/firewall и не заявлять network isolation там,
где её нет. Если запуск требует неразрешённых изменений машины — не выполнять.

Прототип должен проверить:
- lazy initialization, cancellation/owner-close, наблюдаемые ошибки;
- простой static document и интерактивная синтетическая форма с validation/save;
- минимальное отображение существующих нейтральных protocol messages в WebView2
  bridge, без копирования всего Application broker;
- trusted origin/main-frame, bounded payload, stale navigation/session rejection;
- блокировку popups/downloads/неразрешённых схем и недоверенного сообщения;
- resize/focus/DPI, явный final exit и scoped cleanup.

Исследовать как сохранить существующую отдельную owned-host изоляцию. Если
прототип использует in-process WebView2, прямо назвать это ограничением:
он не доказывает equivalence owned child HWND/job/IPC/fault contracts.
Не ослаблять production deadlines и не включать no-sandbox/ignore-certificate.
Не обещать локальному renderer интерактивные возможности без runtime проверки.

## 4. Проверки и измерения (около 1.5 ч)

После реализации логики/визуала прототипа выполнить meaningful automated checks
и finite supervised GUI сценарии. Область GUI — только собственный DocView
evaluation harness на стенде. Не автоматизировать другие приложения.
Не запускать тяжёлые GUI/profiling одновременно с Agent A на общем desktop;
при занятом стенде завершить headless work и точно отметить отложенные измерения.

Сравнивать одинаковую synthetic fixture и одинаковые build/publish режимы:
- Release x64 framework-dependent app payload без Runtime и без debug symbols;
- отдельный installed Runtime / initial download, package ZIP и .NET prerequisites;
- cold/warm start нескольких прогонов, peak memory дерева собственных процессов,
  число процессов, 1 и несколько views, owner close/late events;
- Runtime absent и initialization failure, cancellation, hang deadline, cleanup;
- если existing tools позволяют без elevation, короткое наблюдение network
  connections собственного process tree на синтетике с указанным временем.
  Metadata only; без TLS interception/документных тел/общемашинного packet capture.
  Не наблюдённый трафик ≠ отсутствие сбора и будущей отправки.

Scripts/fixtures/test code в experimental root. Не коммитить bin/obj/packages,
Runtime DLL, profile, cookies, dumps, traces или screenshots. Числа и sanitized
results — в feature docs. Новые local outputs только в принадлежащих эксперименту
временных каталогах; cleanup не затрагивает чужие WebView2/Edge/DocView processes.
Focused format/verify для собственных файлов. Проверить git diff whitelist.

## 5. Завершение (около 0.5 ч)

В `docs/features/browser-engine-evaluation/` передать:
- requirements-and-baseline.md;
- implementation-plan.md;
- options-and-privacy.md;
- measurements.md с командами, versions, bytes/MiB, provenance и UNKNOWN/BLOCKED;
- validation.md с ожидаемым/фактическим результатом;
- migration-candidate.md: точный будущий whitelist, mapping CefSharp→WebView2,
  deployment prerequisites, privacy blocker, compatibility gaps, rollback;
- handoff.md: base SHA, code/test commits, перечень файлов, проверки, recommendation.

Сформулировать два отдельных вывода: пригодность по размеру/формам и соответствие
требованию полного отключения telemetry. Не подменять второй первым.
Handoff может честно завершить исследование выводом «WebView2 не проходит strict
privacy gate»; это результат, а не повод бесконечно ждать или ничего не делать.
Если реальные формы недоступны, production parity остаётся UNKNOWN.

Обычный commit/push только своей audit-ветки по существующим правилам.
После handoff — review координатора; ошибки сначала исправляются. Самостоятельно
не переключать основной DocView, не удалять CefSharp, не открывать B14 integration
и не начинать следующий этап.
