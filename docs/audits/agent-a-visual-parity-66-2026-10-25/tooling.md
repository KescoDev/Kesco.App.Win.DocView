26.10.2026, actual GUI follow-up: tooling smoke passed on real product ArchiveChoice
view at user-confirmed100%/150%, corroborated by WPF scale1/1.5 and windowDPI96/144.
Unchanged repeats0pixels; deliberate6DIP shift detected (237/559pixels).
Raw passports retain UNKNOWN physical-monitor field; separately annotated session
receipts explain evidence. [100%](actual-gui-100-percent-2026-10-26.json),
[150%](actual-gui-150-percent-2026-10-26.json),
[actual PNG/passport index](captures-2026-10-26/index.json).
Earlier BLOCKED/NOT_RUN passages below describe earlier attempts; full three-pilot
visual/behavior acceptance remains OPEN. Latest disconnectedRDP again denies
GetCursorPos; no further physical capture has been claimed.

# A66.1 — developer tooling checkpoint

26.10.2026. CLI/setup и сборки готовы; physical screenshot/UIA smoke **BLOCKED**.
Это подготовка tooling, не legacy baseline и не визуальная приёмка пилотов.

Существующий portable Node24.22.1/npm11.19.1 переиспользован без reinstall и PATH
изменений. Официальная [release matrix](https://nodejs.org/en/about/previous-releases)
подтверждает v24 Krypton LTS. ZIP совпал с
[SHASUMS256](https://nodejs.org/dist/v24.22.1/SHASUMS256.txt):
`D2046D28C2C3DCD211AC5145C0BF30E2047EF9DFB306693C8C6E2ECCD8B95FA5`;
Authenticode — Valid, OpenJS Foundation.

FlaUI.Core/UIA2/UIA3 закреплены5.0.0; official NuGet stable indexes и скачанные
официальные nupkg проверены, bytes совпадают с cache. В `toolchain.json` отдельно
записаны raw archive SHA512 и NuGet lock content hash. [FlaUI.Core5.0.0](https://www.nuget.org/packages/FlaUI.Core/5.0.0),
[UIA2](https://www.nuget.org/packages/FlaUI.UIA2/5.0.0),
[UIA3](https://www.nuget.org/packages/FlaUI.UIA3/5.0.0) используются только dev-tool
проектом Inspector. `dotnet restore --locked-mode` прошёл.

Локальные [pixelmatch8.0.0](https://registry.npmjs.org/pixelmatch/latest) и
[pngjs7.0.0](https://registry.npmjs.org/pngjs/latest) совпали с official registry;
точные versions/SRI/URLs закреплены package-lock. Явный
`npm ci --ignore-scripts --no-audit --no-fund` прошёл. VS Community2026
18.11.12306.390 с XamlDiagnostics и SDK26100 x64 Inspect7.2.0.0 уже установлены;
Snoop/Accessibility Insights не требуются, дополнительных system installs не было.

## Воспроизведение

Из `tools/validation/visual-parity` в PowerShell7:

```powershell
.\Setup.ps1 -Build
.\Inventory.ps1 -OutputPath C:\Dev\StandRecovery-2026-10-25\inventory-unique.json
$node="$env:LOCALAPPDATA\DocViewDevTools\node-v24.22.1-win-x64\node.exe"
& $node .\smoke-cli.mjs C:\Dev\StandRecovery-2026-10-25\cli-smoke-unique
# Только на свободном доступном desktop:
.\Run-Smoke.ps1 -ArtifactDirectory C:\Dev\StandRecovery-2026-10-25\physical-smoke-unique
```

FixtureHost использует уже собранные approved Native product references;
`BuildProjectReferences=false` предотвращает неявную product/worker пересборку.
Inspector и FixtureHost собраны с0errors. Fixture показывает настоящий
`NativeSaveArchiveWindow` с mock archive choices и без SQL/native-save authority.
Это настоящий product view в QA host, а не normal app entry или legacy baseline.

## Результаты и границы

- CLI comparator: PASS, identical0pixels; controlled button shift6DIP обнаружен
  geometry check и416changed pixels. Эти PNG авторские unit inputs; actual
  screenshot/UIA proof ими не заменяется. Созданы PNG overlay/diff и HTML report.
- Первый owned-host15376 завершился0: Inspector выявил taskbarless window без
  `MainWindowHandle`. Добавлен optional exact HWND из `ready.json`, проверяемый
  через HWND→PID; исходная неудача сохранена.
- Второй owned-host16532 завершился0 через `close.request`. После HWND/PID
  проверки `GetCursorPos` вернул AccessDenied5. Inspector отказал до capture/UIA;
  повторов после desktop denial не было. UIA3/UIA2/physical PNG — NOT_RUN.
- Fixture runtime сообщил scale1.25; это не physical100/150% acceptance. DPI,
  theme, RDP session, culture и fonts не менялись. Inventory записывает реальные
  build26300.9711, culture/theme и SHA256 fonts; UIA не выдаётся за font passport.
- Inspector имеет внешний30s deadline, дерево ограничено2000узлами/24уровнями/
  20s. Capture требует доступный desktop и foreground exact target, не вводит
  input. Закрываются только owned fixture/inspector процессы.

`TargetWindowDpi` отдельно от physical monitor/session DPI: Microsoft
[GetDpiForWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getdpiforwindow)
возвращает96 для DPI-unaware окна, system DPI для system-aware и monitor DPI
для per-monitor-aware. Поэтому96 у legacy не доказывает physical100%.
[GetDpiForMonitor](https://learn.microsoft.com/en-us/windows/win32/api/shellscalingapi/nf-shellscalingapi-getdpiformonitor)
также зависит от awareness вызывающего процесса; не используется как неявная
подмена. Inspector требует per-monitor-aware observer и явно записывает
coordinate spaces; [UIA bounding rectangles](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-screenscaling)
имеют physical coordinates. PhysicalMonitorDpi остаётся UNKNOWN без отдельного
подтверждения session/monitor. Comparator отказывает при UNKNOWN, не берёт
TargetWindowDpi и не масштабирует PNG. CLI smoke проверяет этот отрицательный
случай; его96 — authored test scale, а не измерение монитора.

Evidence pointer: `C:\Dev\StandRecovery-2026-10-25\current-a66-tooling-run.txt`.
Каталог: `C:\Dev\StandRecovery-2026-10-25\a66-tooling-reactivated-6b61f50023db4e81b74940d957fc977c`.
Там сохранены setup/build logs, official nupkg bytes, CLI reports, оба failed
physical attempts, normal-exit supervisors и historical pre-reactivation
toolchain. Current source pins — `tooling-source-pins-stage2-frozen.json`
(stage1 pins сохранены отдельно); компактные версии/границы —
[tooling-receipt.json](tooling-receipt.json), tool versions —
[toolchain.json](../../../tools/validation/visual-parity/toolchain.json).

Нужны доступный desktop и отдельный реальный physical smoke, затем calibration
на matching DPI/client size для пилотов. Same-view smoke сопоставляет уникальные
AutomationId; semantic mode требует explicit reviewed runtime binding. SQL/A65 GUI/real mail/print/fax,
product source/dependencies, protected host и поставка не затрагивались.

## Stage2 — semantic comparator и capture-race review fix

Первая frozen-квитанция/карта сохранены в evidence как
`tooling-stage1-frozen-receipt.json` и `tooling-stage1-frozen.md`; старые pins не
выдаются за новые. Astra source review нашёл race между UIA traversal и capture.
Inspector теперь сверяет HWND→PID/foreground и точные window/client bounds,
origin/DPI/awareness перед capture и после каждого снимка; PNG сохраняются лишь
после этих проверок. Build0warnings/0errors. Runtime race-proof после отказа
desktop не запускался; повторный code review Astra закрыт без P1/P2 (26.10.2026).

`semantic-mapping.schema.json` и `SEMANTIC-MAPPING.md` описывают точные
AutomationId/Name/ControlType selectors и обязательную provenance. Source-only
`SOURCE_CANDIDATE_NEEDS_RUNTIME_BINDING` отказывает actual comparison; source
field names не превращаются автоматически в UIA IDs. Runtime mapping пинует оба
passport SHA и не принимает authored input. Для CLI smoke есть отдельный
Purpose `AuthoredSemanticSmoke`.

Semantic CLI:12/12 PASS — different technical IDs→zero geometry/pixel changes,
shift, missing/ambiguous/duplicate mapping refusal, DPI unknown refusal,
source-candidate/runtime-claim refusal и independent Enabled fact mismatch.
Font facts остаются UNSUPPORTED при отсутствии данных; unmapped actionable nodes
выведены для review без требования1:1 technical tree. Повтор same-view CLI PASS
(0/416pixels,6DIP,unknownDpiRejected). Все PNG этого CLI — authored inputs,
не реальные legacy/product снимки; actual screen/UIA и100/150% остаются BLOCKED.

## Закрытие ревью инструментов — 26.10.2026

Astra: capture-race P2 CLOSED, новых P1/P2 нет. Точные SHA и результаты
повторной CLI/build проверки: [заключение](tooling-review-closed-2026-10-26.json).
Это закрытие source review инструментов; A66 и фактическая визуальная приёмка
не завершены. Physical GUI/UIA, эталоны legacy и 96/144 DPI остаются OPEN.
