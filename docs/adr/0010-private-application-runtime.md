# ADR 0010 — один private .NET runtime для Windows-поставки

Принято для тестового дистрибутива по указанию пользователя 04.10.2026.
Production packaging остаётся приёмкой B20.

Дополнение B19/B20 09.10.2026: тот же private runtime используется opt-in
LegacyHost и новым finite read-only DeploymentProbe. Native imaging DLL остаются
физическими в shared режиме. Поставка фиксирует exact source/tree и patch,
hashes физических файлов, SDK/runtime provenance, лицензии, NuGet metadata
SBOM и ZIP. Installed runtime hashes не заменяют upstream provenance review;
этот gate и clean-machine/ordinary rights/SQL2008R2 остаются в acceptance matrix.
Preflight без SDK и server-side product startup не доказывает workstation/IP
контракт приложения.

## Контекст

DocView, imaging worker и Chromium host — отдельные процессы. Три self-contained
публикации дублируют .NET; single-file каждого процесса лишь упаковывает эти копии.
Исходный комплект: 1010765758 байт. Исключение vendor PDB, дублирующих host locales
и сжатие main bundle: 747980234 байт. Перенос обработчиков в UI ради размера
нарушил бы изоляцию. Общий системный runtime требует установки и допускает
непредвиденный patch roll-forward. Собственная стандартная .NET layout позволяет
поставлять один комплект runtime без системной установки.

## Решение

- Все три apphost — framework-dependent single-file EXE. Только собственный
  managed BrowserHost/contracts входят в его bundle; CEF включает физические
  mixed-mode/native assemblies, subprocess и resources/locales. Весь комплект автономен, отдельный EXE без
  Runtime/helpers/config/лицензий не является полным приложением.
- Один `Runtime/host/fxr/<version>` и стандартные shared frameworks
  `Microsoft.NETCore.App` / `Microsoft.WindowsDesktop.App`, одной patch-версии.
- `.NET 10 AppHostDotNetSearch=AppRelative`: `Runtime` для main,
  `../Runtime` для helpers. Нет system/env fallback; machine/user env не меняется.
- CEF subprocess наследует process-local DOTNET_ROOT[_X64] из **уже загруженного**
  private runtime при наличии package marker. Это не путь из IPC/БД/веб-страницы.
- Стенд копирует точную installed .NET10 patch-версию вместе с LICENSE и
  ThirdPartyNotices. B20 требует воспроизводимый проверенный источник runtime,
  hash, security updates и проверку clean-machine native prerequisites.
- Bundle compression SDK поддерживает только для self-contained EXE; shared
  режим оставляет её выключенной. Для передачи сжимается весь комплект ZIP.
  Trimming/AOT и IncludeAllContentForSelfExtract не используются.

## Проверка и последствия

Finite GUI проверяет actual coreclr origin main/helpers в private Runtime, native
PDF/TIFF, реальный Chromium и process shutdown. Это не заменяет clean-machine,
production URL/SMTP/native master и SQL2008R2 parity. Runtime patch обновляется
нами в комплекте отдельно для каждой OS/architecture. Расположение журналов —
рядом с main EXE, независимо от cwd/извлечения bundle.

[Структура и команды](../deployment-stand.md).
[Официальный apphost search contract](https://learn.microsoft.com/en-us/dotnet/core/deploying/#configure-net-install-search-behavior),
[single-file contract](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview).
