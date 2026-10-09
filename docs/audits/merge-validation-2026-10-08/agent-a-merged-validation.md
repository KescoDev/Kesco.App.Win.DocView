# MERGE-VAL-04 — завершённая проверка merge, агент А

**Status: COMPLETE. Result: SUCCESS_SCOPED.** Проверены изменения merge и прямые стыки. Финальные scoped-проверки прошли; четыре исходных отказа обёрток/окружения сохранены отдельно ниже. Это не утверждение, что исходные обёртки прошли с первого раза, и не production acceptance.

Проверяемый product SHA **`614c81105544afcc5e0be3f496d1f9fed5e5cac0`**, tree **`8424a63bb255b9d0f075b7df1c7ddfff763a9b6f`**. Предыдущая integration `a1f6aff89639ec494cfcc2d35588c0d8c33f0540`; включённые heads Б `e54544b4e2d8086a968b3417a442cc3b1cdcf96e`, А `b6d8170b303201700403decdc0f3891e24fb9b8c`. Scope — 226 paths из coordinator manifest. Задание прочитано в integration `832a782`, этот docs SHA не подменяет product SHA.

[Машиночитаемый отчёт](agent-a-merged-validation.json) содержит полный фильтр/148 имён тестов, test→path mapping, binary/proof/harness hashes, состояния кнопок, pixel hashes, SQL baseline и отдельные receipts всех попыток.

## Среда и происхождение

08.10.2026; Windows 10.0.26200, SDK 10.0.401, .NET 10.0.12, SessionId 3, 8 логических CPU. ОС видит 20 410 792 KiB RAM; перед работой проверены свободные память и диск. Существующий corpus использован без генерации новых тяжёлых файлов.

- Root checkout оставлен в `codex/docview-rewrite`; пользовательский untracked `DocumentEditingHostService.cs` не изменён, SHA256 `3EBE6FE72D69E16CE8ACE151578C25E84B334C952D39A038AB8C54FDDE48A9AA`.
- Все сборки и исполнения: отдельный detached `C:\docView_migration\dv-mv04` на exact product SHA. Свежие Release binaries; WPF собран с настоящими BrowserHost/LegacyHost/ImagingWorker deployments. Не использованы binaries другой ветки.
- Отчёт и только новые harness copies: существующая A-ветка `codex/agent-a-b15-b18`, checkout `C:\docView_migration\dv-mv04-report`. Product/Guard/SQL definitions не менялись. Новых development branches нет.
- Raw TRX, UI captures, synthetic outputs, logs и receipts остаются в `%TEMP%\dv-mv04-f864e141`; в Git только безопасные summaries/hashes и harness.
- После GUI все исходные binary hashes повторно совпали; tracked product diff пуст. На финальном осмотре соответствующих процессов текущего сеанса нет.

## Результаты и привязка к изменениям

| Область / изменённые контракты | Проверка | Результат |
| --- | --- | --- |
| WPF composition, Application/Infrastructure/Persistence, imaging/helper deployment | Release WPF и шесть необходимых proof/test проектов; Debug UiAutomation driver | PASS. WPF 0 ошибок/предупреждений; в PreMerge.Supervisor одно CS8632, linked BrowserProcessJob.cs:31 |
| DocumentSave, held import/rename, UDC/fax capture, CAS/cleanup, DocumentOutput, Mail/Printing/Acquisition/Fax, viewport/native PDF | Только выбранные классы и методы, последовательные collections | **148 passed, 0 failed, 0 skipped**, 2 мин 55 с; full suite не запускался |
| DemoIncomingDesktop/factory/window и durable terminal authority | `Test-DesktopRecoveryWiring`: initial и отдельный reopen process | **44/44 проверок**: 33 initial + 11 reopen; все actual buttons и terminal proofs согласованы |
| Main menu → incoming → реальные реквизиты B13 → restart | IncomingRestart с отдельным menu-readiness harness | PASS: потеря ответа, original переименован, исходный journal найден, **одно canonical image**, исходник сохранён, два normal process exits |
| EditorViewportLoadCoordinator и bounded native PDF preparation | Один fixed `Test-PreMergeCorrections`, без Baseline/OriginalWorker | PASS: TIFF/PDF A→cancel B→A и rapid navigation, совпадают page/revision/pixels при OFF и ON, независимое закрытие/drain |
| Save → open → selected pages → explicit recovery → remainder | UnknownFirst с актуальным cleanup-pending UI ожиданием | PASS: исходный operation восстановлен без resubmit, counts/page metadata проверены после выхода, исходник неизменён |
| Captured image delete с потерей ответа | LostDelete, отдельный запуск после остановки исходного batch | PASS в финальном полностью последовательном запуске: main-image guard, explicit cancel, one-shot removal, original/canonical hashes, исторические файлы сохранены |
| Native local output и main-menu factories B13–B18 | `Test-DocViewLocalOutput` без изменения | PASS: refusal без причины, один collision-safe output, сохранность foreign target, incoming→B13 и fax→B13/association, parent close дожидается mail child |
| Archive merge/document/electronic-form review | `Test-DocViewArchiveReview` без изменения | PASS **только review/refusal**: разные targets, No/Yes confirmation, unavailable backend и absent electronic form; catalog/source hash неизменны |
| Mail compose/history, print, incoming, fax | `Invoke-DocViewB15B18Proof` без изменения, обычный режим | PASS: **7/7 фактических окон закрыты**, 8 групп проверок; Unknown/no resend, cancellation/releases, lazy history/subscription, WPF preview/PDF, fax reconciliation |
| Локальные master/WSC/Kesco_XP зависимости | Точечный read-only baseline + numeric GetIP | PASS в обозначенной области; подробности ниже |

Native-mark tests реально читают результирующие TIFF/PDF, проверяют appearance/annotations/original; negative cases охватывают invalid mark, malformed second import, источник после rename/replacement, cleanup debt/locked files, Unknown/CAS, отдельные Download/Email/Print rights/audit и finished-stream ownership. Это не только mock GUI assertions: native tests работают с worker, GUI — с actual WPF; transport endpoints остаются synthetic.

Desktop recovery проверил stable authority до/после lazy init; Unknown блокирует Import/NewImport; два CleanupFailed оставляют только Reconcile; clean NotStarted включает только явный NewImport. Wrong actor/capture/missing original не превращаются в terminal proof. Старый intent не повторяет prepare/dispatch; новый получает другую identity. Во втором процессе исходные журналы прочитаны без нового import/prepare/dispatch. Private editing files после drain: 0.

Mega PDF: **877 338 012 bytes**, SHA256 `175B989B08DE6BB6B02EED95838F0ABC5FEA46FB052777F288C1E3A2C9A3A8B2`. Проверены все **8 strict geometry pages**, MediaBox/EffectiveBox 600×800, QuarterTurns 0. Подготовка 3734 мс; worker peak committed **119 844 864 bytes**, peak working set **143 958 016 bytes**. Лимит decoder job остался **512 MiB** (`Content/DecoderJob.cs`), не повышался. Vector PDF — 1000 страниц; отмена началась после появления worker partial и оставила 0 private files. Malformed PDF/очистка дополнительно прошли в focused tests. В четырёх комбинациях TIFF/PDF × cache OFF/ON возвращён верный кадр, normal close по двум окнам, private files 0. Это scoped correctness regression, не новый полный performance benchmark; default cache OFF сохранён.

## Первые отказы и отдельные исправления harness

Ни один failed receipt не заменён успешным. Дополнительные исполнения имеют новые artifact directories и конкретное изменение условий.

1. **`incoming-restart`: FAIL**, `Incoming menu unavailable`, шаг 3. Исходная обёртка немедленно читала popup после Expand и не записывала count/enabled, поэтому точная причина первого наблюдения не установлена. Commit **`2eb24d7`** добавляет в новом root ограниченное ожидание 10 с и запись наблюдений; exact identity/unique/enabled/Invoke и все дальнейшие проверки сохранены. В успешном запуске оба меню были единственными и enabled с первого записанного наблюдения; это не доказывает причину первого отказа.
2. **`incoming-observed`: FAIL** после прохождения menu, отсутствовал Debug `DocView.UiAutomation.exe` в fresh checkout. Собран driver из того же source, 0 ошибок/предупреждений. `incoming-driver-ready` прошёл полный restart и release. Это пропущенная зависимость тестового запуска, не изменение продукта.
3. **`save-scoped`: FAIL**, ожидание старого generic Unknown status. Фактически `Save.New.Status` показывал «Результат сохранения получен. Освобождение рабочих файлов не завершено; повторите проверку.», Recover=true, Accept=false. В merged source `DocumentSaveCoordinator` устанавливает CleanupPending перед подготовкой; `DocumentSaveViewModel.Apply` ставит CleanupRequired выше generic Unknown. Commit **`fc1b3f3`** разрешает это точное состояние текста, сохраняя проверки кнопок и весь дальнейший recovery/remainder/catalog/hash путь. `subset-current-contract` завершил его успешно. CleanupPending здесь сам по себе не доказывает ошибку удаления файлов или повторный dispatch.
4. Исходный batch остановился на subset, поэтому commit **`295f943`** выделил **тот же** независимый DeleteRecovery без изменения самого сценария. В `delete-independent` scenario и supervisor PASS/exit 0, но **lease FAIL `StandPostflightSurvivors`**. Guard не записал identities найденных посторонних процессов. Одновременно выполнялись диагностические PowerShell-команды с validation paths; это возможная причина, не доказанная атрибуция. Следующий inventory пуст; чужие процессы не завершались. Единственный повтор `delete-exclusive`, уже без параллельных shell-команд, дал PASS сценария, actual owned exit и release. Исходный lease остаётся FAIL.

Все четыре новых файла находятся только в `tools/validation/merge-2026-10-08/`; полные commit SHA и SHA256 в JSON. Исходные wrappers, product и Guard не изменены. PowerShell parser и `git diff --check` проверяют новые файлы; C# изменений нет, полный format/build повторно не требуется.

Guard core blobs совпадают с manifest: StandLeaseGuard `8012ceb658a2d445f279dddeae4716f2b10674f1`, CompletedDialogStandGuard `974e976e9e10a3ee3d4c63f3354284cfb416d845`. Local/session mutex, finite independent supervisors, actual retained process identities/pipes сохранены. В финальных успешных runs — normal exit 0, own exit proven, mutex returned, release-success; features forced cleanup=false. В failed runs собственные процессы тоже исчезли, но это **не** превращает failure cleanup в успешное исполнение. Финальный inventory пуст.

## SQL baseline и границы готовности

На localhost фактически обнаружены шесть master procedures (`sp_CopyDocImage`, `sp_CreateDocImage`, `sp_Delete`, `sp_Delete_Документ`, `sp_FileSize`, `sp_GetIP`) и extended `xp_SendIpMessage`. Definition hashes сохранены в JSON, полного schema/column audit не было. Ole Automation=1, xp_cmdshell=1, show advanced options=0; ничего не переключалось. Local `Domain Users` — database role, members=0: это **не** доказательство доступа обычного пользователя.

DLL `C:\SCRIPTS\Kesco_XP.dll` совпадает с заявленным SHA256 `5E658A3B4CC0D661EEAA4731C242D99B0A507A12C69D205E34FCC3989C536EF2`. Три WSC ProgID/CLSID/ScriptletURL фактически зарегистрированы на локальные файлы, их hashes проверены. GetIP IPv4 fix присутствует; numeric workstation IDs длиной 7/9/11/15 вернулись правильно. Без DNS-вызовов, переустановки, Repair-GetIP, DDL/grants/options mutations.

Install receipt сверён: 7 SQL objects, 3 WSC. Предыдущие move/copy exact-hash/loopback UDP receipts использованы **как исторические**, не повторный прогон на merged SHA. Tiny 14-byte fixture доказывает перенос байтов, не валидный TIFF и не UI archive save. Исходный package `legacy_addons/master` сейчас отсутствует; установленные компоненты присутствуют, повторный deployment не выполнялся. Identity class: Windows auth / SQL sysadmin; non-sysadmin/ACL/DNS/cross-machine WMI и destructive business delete не проверены.

Изменённые production SQL reviewed по source: `Mail/SqlMailBusinessAudit.cs`, `Printing/SqlPrintBusinessAudit.cs`, `Fax/SqlFaxWorkspaceStore.cs`; параметризованные read/write targets, INSERT/UPDATE, SCOPE_IDENTITY, ROW_NUMBER/TOP/DATEADD, без новых server-owned writes. CapturingDatabase contract tests прошли. Runtime SQL Server **2022 16.0.1000.6**, поэтому SQL2008R2 — **source compatibility assessment**, не runtime acceptance. SQL2022 installation scripts не смешиваются с production adapter SQL.

## Команды воспроизведения

Рабочий каталог exact detached checkout. `$R` — новый private TEMP каталог; `$Corpus` — существующий exact corpus, hash которого проверяет proof. Harness files берутся из указанных отдельных A commits, binaries продукта не заменяются.

```powershell
dotnet build src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj -c Release -m:1 -nr:false -p:UseSharedCompilation=false -v minimal
# Затем шесть проектов из JSON Builds, те же параметры + -p:DocViewSkipPublishedWorkers=true.
dotnet build tools/DocView.UiAutomation/DocView.UiAutomation.csproj -c Debug -m:1 -nr:false -p:UseSharedCompilation=false -v minimal
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter $Filter --logger 'trx;LogFileName=focused.trx' --results-directory "$R/tests" --blame-hang-timeout 3m --blame-hang-dump-type none
& tools/validation/pre-merge/Test-DesktopRecoveryWiring.ps1 -ArtifactDirectory "$R/desktop-recovery"
& tools/validation/merge-2026-10-08/Test-DocViewIncomingRestart.ps1 -ArtifactDirectory "$R/incoming"
& tools/validation/pre-merge/Test-PreMergeCorrections.ps1 -ArtifactDirectory "$R/viewport-pdf" -CorpusDirectory $Corpus
& tools/validation/merge-2026-10-08/Invoke-DocViewSubsetProof.ps1 -ArtifactDirectory "$R/subset"
& tools/validation/merge-2026-10-08/Invoke-DocViewDeleteProof.ps1 -ArtifactDirectory "$R/delete"
& tools/validation/b13-b14/Test-DocViewLocalOutput.ps1 -ArtifactDirectory "$R/local-output"
& tools/validation/b13-b14/Test-DocViewArchiveReview.ps1 -ArtifactDirectory "$R/archive-review"
& tools/validation/b15-b18/Invoke-DocViewB15B18Proof.ps1 -ArtifactDirectory "$R/features"
```

`$Filter` — точное значение JSON TestFilter. Collections принудительно последовательные через ignored output `xunit.runner.json`: parallelizeAssembly=false, parallelizeTestCollections=false, maxParallelThreads=1. Все GUI команды и диагностические shell-команды выполнять последовательно; не совмещать с build/tests. Исходные failed команды/директории отражены в JSON GuiAttempts/FirstFailures и сохранённых logs.

## Handoff и оставшаяся работа

**Нативное сохранение в архив в этом merge ещё не подключено.** Результаты simulator не объявляются SQL archive IDs/production parity. Пользователь отдельно потребовал убрать simulator из production save flow, затем прямо поручил А не внедрять это сейчас, а закончить GUI и отчёт.

- **Б, следующий completion package:** реальный original SQL/master archive save, valid TIFF/PDF → metadata/link/person/follow-ups → reopen, права обычного оператора/ACL; native mutation inventory/transaction/trigger contracts и B14 actual archive selection→fresh rights→Download audit→mark→finished lease. Наличие master больше не является missing-dependency gate.
- **А, следующий package:** B15 EWS, B16 native print/UDC, B17 real folder/scan, B18 configured fax в своих feature roots. Реальные EWS endpoints/credentials, printer/UDC/scanner/fax protocol не получены через установку master; текущие synthetic proofs не закрывают эти gates.
- **Координатор:** review настоящего scoped результата, сохранить исходные отказы, затем создать назначенные completion branches/tasks. Самостоятельно переход не выполнен.

OUT_OF_SCOPE: full suite/benchmark/31-form matrix, включение cache по умолчанию, изменение схемы/колонок/server workflow, production writes, реальные отправки/печать/факсы и повторная установка зависимостей. Нерешённой воспроизводимой ошибки продукта выбранные проверки не подтвердили; причины первого мгновенного menu observation и конкретная identity первого postflight survivor остаются неустановленными.
