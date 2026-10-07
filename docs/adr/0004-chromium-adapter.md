# ADR 0004 — CefSharp/CEF и изолированный браузерный адаптер

Дополнение 07.10.2026: [ADR 0011](0011-temporary-legacy-ie-adapter.md) описывает
временный opt-in MSHTML POC для document electronic forms. Chromium остаётся
default/selector engine; реальная Legacy навигация закрыта ресурсным gate.

02.10.2026. Engine выбран пользователем и повторно подтверждён после разрешения
сравнить Microsoft WebView2. Реализация B10 в работе; runtime/GUI ещё не проверены.

## Контекст и сравнение

Electronic Data должен показывать современную веб-форму внутри DocControl;
Application/Domain не зависят от browser objects, WPF или COM. Production URL
выбора лиц/сотрудников пока отложены. HTTP callback имеет отдельный протокол.

WebView2 поддерживает WPF и имеет Evergreen Runtime с автоматическими обновлениями.
У проверенного SDK 1.0.4258.31 BSD-текст лицензии; нельзя переносить его условия
на весь Microsoft Edge Runtime. Наличие GitHub samples также не доказывает
открытость реализации Runtime. Более полный open-source продукт не установлен;
явного преимущества для текущего функционального контракта нет. Поэтому
сохраняем выбранный пользователем CefSharp. Скорость движков на наших формах
не измерена; этот выбор не является результатом benchmark.

Рассмотрены CefSharp.Wpf OSR, CefSharp.Wpf.HwndHost и отдельный browser host.
OSR передаёт растровые кадры в WPF; native HwndHost избегает этого дополнительного
кадрового копирования, но имеет airspace ограничения. In-process Cef.Initialize/
Shutdown не даёт остановить зависший native вызов. CefSharp не реализует sandbox.

## Решение

- CefSharp.Wpf.HwndHost 152.0.100, x64, .NET 10, C# WPF без WinForms/XAML в нашем коде.
- Отдельный owned host process на browser view: native child HWND внутри WPF
  adapter. Основное окно не загружает libcef и не вызывает Cef.Initialize/Shutdown.
- Общий browser IPC contract: length-prefixed JSON до 16 KiB, один подтверждаемый
  command, bounded event queue, allowlist HTTP(S) origins; capability bootstrap
  передаётся по private stdio, никогда в command line/URL/logs.
- Не более четырёх активных hosts; native-cold startup до 40 секунд,
  navigation/прочие commands до 20 секунд (общий Show deadline 65 секунд),
  shutdown до 5 секунд; owner close отменяет задачи и завершает свой process tree.
  Job ограничивает дерево 16 процессами и 1 GiB committed memory. Лимиты являются
  начальными защитными bounds, производительность/достаточность ещё не измерены.
- Host получает только необходимое OS-окружение, без DB credentials. Popups,
  downloads, arbitrary local/executable schemes и произвольные .NET JS objects
  запрещены. Certificate/auth errors не обходятся. HTTP listener остаётся
  отдельным Application/Infrastructure adapter, не browser-dependent workflow.
- Изоляция lifetime/fault/resource не является защитной песочницей. Проект не
  обещает sandbox Chromium и не включает недоступные production pages на стенде.

## Последствия и приёмка

Нужны собственная поставка/обновление Chromium, VC++ runtime и полный набор notices
именно выбранной версии. BSD CefSharp/CEF не описывает лицензии всех Chromium
components. Аудит binary notices и возможных дополнительных distribution obligations
должен быть завершён до утверждения production distribution. Не объявлять проверенный
NuGet LICENSE полным аудитом bundled runtime.

Проверки после всей логики и визуала B10: запуск/реальная загрузка, parent ownership,
DPI/resize/keyboard/focus/native airspace, finite unexpected state, malformed/oversize
IPC, allowed/denied resource origins, callback bootstrap, owner close, forced hung
host cleanup и отсутствие чужих процессов в cleanup. Отдельно реальная production
form navigation/save в B11/B13; local HTML лишь simulator wire contract.

Источники: [CefSharp usage](https://github.com/cefsharp/CefSharp/wiki/General-Usage),
[HwndHost source](https://github.com/cefsharp/CefSharp.Wpf.HwndHost),
[CefSharp BSD](https://github.com/cefsharp/CefSharp/blob/master/LICENSE),
[WebView2 SDK license](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4258.31/License),
[WebView2 distribution](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution).
