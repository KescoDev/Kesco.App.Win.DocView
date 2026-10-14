# DocView.Browser.LegacyHost

Temporary .NET10 Windows MSHTML/WebOC owned process (x64 by default; optional x86); C# WinForms/STA only here.
Electronic forms and selectors default to this Legacy host. Private stdio protocol,
job/deadlines and the engine-neutral WPF adapter are reused unchanged.

**User-authorized domain-stand compatibility mode (12.10.2026).** Native HTTP(S)
navigation is enabled; managed allow-list enforcement is OFF by default.
`DOCVIEW_BROWSER_ENFORCE_ORIGINS=true` restores managed navigation checks.
Cross-origin resources are handled by native MSHTML/WinINet; this is not a sandbox.
TLS and Windows authentication keep their native behavior. Loaded is published
after native main-document completion, rather than immediately after Navigate.

There is no script bridge, environment/page-controlled executable, registry setup,
global IE policy change or cache/cookie clearing. WinINet user state can be shared.
One owned STA disposes COM/events; matching the verified parent's thread DPI context
precedes child creation. TopLevel=false and post-Show attachment checks preserve
WS_CHILD ownership. Ready also requires completion of the fixed internal about:blank;
its narrowly scoped initialization exception grants no IPC navigation permission.
This is fault/lifetime isolation, not a sandbox.

Selector answers in this host use only the original `Document.Cookie` contract:
native page-close → `DlgRez`/`RetVal` → encoded `%1E` records / `%1F` fields.
The host-private captured selector context supplies session/origin/capability;
none is injected into the page. Only selected IDs or cancellation cross stdio,
through the existing Application reauthorization pipeline. Captions and unrelated
cookies are not transmitted. HTTP and JavaScript callbacks are not alternative
answer sources in LegacyHost. Cookie replies retain exact session correlation and
actual main-document origin checks independently of the optional navigation list.

Configuration/removal/gates: [ADR0011](../../docs/adr/0011-temporary-legacy-ie-adapter.md).
Evidence: [A handoff](../../docs/features/legacy-ie-adapter/agent-a-handoff.md).

## Сборка LegacyHost x64 / x86

По умолчанию LegacyHost собирается для x64. Для отдельной 32-битной сборки
передайте `DocViewLegacyHostArchitecture=x86`. Параметр применяется только
к проекту LegacyHost; DocView и ImagingWorker остаются x64.

Из корня репозитория:

```powershell
dotnet build src/DocView.Browser.LegacyHost/DocView.Browser.LegacyHost.csproj -c Release -p:DocViewLegacyHostArchitecture=x86
```

Framework-dependent публикация для установленного .NET 10 Desktop Runtime **x86**:

```powershell
dotnet publish src/DocView.Browser.LegacyHost/DocView.Browser.LegacyHost.csproj -c Release -p:DocViewLegacyHostArchitecture=x86 -r win-x86 --self-contained false -o artifacts/legacy-host-x86
```

Самодостаточная публикация с отдельным runtime x86 для машины без доступа к интернету:

```powershell
dotnet publish src/DocView.Browser.LegacyHost/DocView.Browser.LegacyHost.csproj -c Release -p:DocViewLegacyHostArchitecture=x86 -r win-x86 --self-contained true -o artifacts/legacy-host-x86-self-contained
```

В последнем случае runtime скачивается на машине сборки и входит в результат.
Runtime x64 из общей папки `Runtime` не подходит для процесса x86. Для смешанной
поставки нужен отдельный runtime x86 или его системная установка; существующий
профиль общей поставки этим параметром автоматически не изменяется.
На целевой машине также нужен зарегистрированный 32-битный Silverlight.

Для явной сборки x64 замените значение параметра на `x64` и RID на `win-x64`.
RID и PlatformTarget должны соответствовать параметру; несовместимые значения
отклоняются. Restore и результаты сборки разделены по RID, поэтому x86/x64
можно собирать последовательно без очистки.

Проверка 14.10.2026: Release x86 и стандартная Release x64 успешно собраны;
apphost имеет PE Machine I386 и AMD64 соответственно. Неподдерживаемая
архитектура отклоняется. Проверка Silver4JS на целевой машине ещё требуется.
