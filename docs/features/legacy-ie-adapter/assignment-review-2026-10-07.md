# Исправления описания legacy IE перед назначением А — 07.10.2026

Координатор сверил пользовательский текст «Вставленный текст(8).txt» с текущим merge product и документацией Microsoft. Исправления внесены **до** назначения в [A-IE-01](../../tasks/agent-a-legacy-ie-adapter.md).

| Исходная неточность/пробел | Исправление |
| --- | --- |
| «ActiveX не требуется», DoD запрещает весь ActiveX-specific code | Разделены плагины страницы и системный ActiveX/COM WebBrowser. Системная hosting integration разрешена только в isolated LegacyHost. |
| Commands Reload/Stop выглядят как уже существующий общий API | В базе только Open/Navigate/Resize/Focus/SelectionReply/Close. Не добавлять лишние команды; внутренний Stop и минимальный versioned extension при необходимости. |
| Generic Browser JSON example не совпадает с конфигом | В базе environment WebFormConfiguration. Engine policy должна быть типизированной и пересекаться с AllowedOrigins. |
| Подключение могло затронуть исправляемый Б DocumentContentSurface | Выбрана ElectronicFormDisplay как общая точка для document surface и electronic form window; B-owned файлы read-only. |
| Отдельный process как достаточная защита | Уточнены STA, message loop, cross-process HWND/DPI/focus, finite COM hang handling; fault isolation не sandbox, CAS неприменим к .NET10. |
| Режим IE можно просто выбрать для каждой формы | FEATURE_BROWSER_EMULATION per executable, не per URL; X-UA-Compatible/doctype/policy и фактический documentMode; reversible HKCU opt-in только для собственного host. |
| Auth/profile как у Chromium | IWA зависит от среды, WinINet может разделять cookies/cache; запрет удаления общего пользовательского cache. |
| Allowlist через Navigate и window.external facade достаточно | Отдельные negative tests subresources/frames/redirects/popups/schemes; top URL не доказывает caller frame origin. |
| Synthetic + недоступная реальная форма могли выглядеть общей приёмкой | Два статуса, real-form/IWA blocker остаётся явным; production writes не разрешены. |

Общие цели исходного задания сохранены: MSHTML отдельным host, x64 first, Chromium default, без Silverlight/нового web↔desktop протокола, без COM в Domain/Application, временный удаляемый adapter. Исторические browser experiments сохраняются в Git ancestry, не активируются.

Runtime MSHTML на Windows координатором не запускался. Этот review исправляет постановку; agent runtime proof и реальная форма остаются работой А.

## Проверенные первичные источники

- Microsoft, WebBrowser (.NET10/WPF): https://learn.microsoft.com/en-us/dotnet/api/system.windows.controls.webbrowser?view=windowsdesktop-10.0
- Microsoft, WinForms WebBrowser: https://learn.microsoft.com/en-us/dotnet/desktop/winforms/controls/webbrowser-control-overview
- Microsoft, FEATURE_BROWSER_EMULATION: https://learn.microsoft.com/en-us/previous-versions/windows/internet-explorer/ie-developer/general-info/ee330730(v=vs.85)
- Microsoft, межпроцессный SetParent/DPI: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setparent
- Microsoft, MSHTML после retirement IE desktop: https://blogs.windows.com/windowsexperience/2022/06/15/internet-explorer-11-has-retired-and-is-officially-out-of-support-what-you-need-to-know/
- Microsoft, CAS не поддерживается современным .NET: https://learn.microsoft.com/en-us/dotnet/fundamentals/syslib-diagnostics/syslib0003

Ссылки сверены координатором 07.10.2026. Системная поддержка API не доказывает совместимость конкретного enterprise image/policy или реальной формы; это проверяется runtime evidence.
