# MERGE-PRE-02 — Agent A handoff, 07.10.2026

**SUCCESS — exact candidate verified; coordinator review pending.**

Задание: [merge-candidate-validation](../../tasks/merge-candidate-validation-2026-10-07.md),
coordinator carrier `2ba13f2eb73f2460bbeab9e76d46778d20ddfe38`.
Source/tested SHA **`c206046d17ea06974bea32bbd89d40ec3561682d`**,
tree **`f43729c7e52ccd418e2762b8ecaa0583a542e936`**.
Родители: integration `b24003c74b19483adadc3cced2d36a66fd5c527b`,
А `a0dc45fb5bd3745b615ab24d25960925e564a810`,
Б `5e1e54a6effbdc1d1550bd01af5d3d2465b9f096`.
Report SHA — commit публикации этого пути, указывается отдельно без self-hash.
[Machine receipt](candidate-agent-a-receipt.json) содержит команды, counters,
binary/tool/artifact SHA256 и actual exit/lease evidence.

## Проверенная версия и окружение

Кандидат открыт в чистом detached worktree
`C:\docView_migration\docview-mpre02-c848a027`; tracked/untracked status пуст
перед сборкой и после всех проверок. Source/test/tool snapshots не заменялись
старой веткой А. По [manifest](../../tasks/merge-candidate-manifest-2026-10-07.json)
проверены8 chosen source blobs,30 exact B whitelist blobs и отсутствие306
исключённых evidence paths. Product commits в кандидате не выполнялись.

Windows `10.0.26200.0`, .NET SDK `10.0.401`, interactive session2.
Actual native windows —96 DPI. Поднятый DPI этим прогоном не заявляется.
Schema/column checks OFF; SchemaGuard только компилировался как часть solution,
не запускался. SQL/save opt-in удалены из test process environment. Production,
browser и внешние интеграции не включались.

## Build и affected tests

Один Release build с restore из candidate:

```powershell
dotnet build 'Архив документов.sln' -c Release -v:q --disable-build-servers /p:UseSharedCompilation=false
```

**0 warnings / 0 errors**, normal native exit0, actual exit/absence PID8612.
Внешний owned-process supervisor: deadline900s, elapsed46.93s; stdout/stderr и
receipt сохранены в fresh TEMP. Build servers отключены для конечного владения.

Один discovery и один affected run через неизменённый
`tools/validation/search-workflow/Invoke-SearchWorkflowTests.ps1`:
Release/no-build/no-restore, `-RunName mpre02-affected -Filter <OR-filter>
-DeadlineSeconds 900`. OR-filter построен из пяти A families и девяти B families
из portable-tests.json; SharedFolderCoordinationTests устранён как duplicate.
Итого13 уникальных семейств, **165 discovered / 165 executed / 165 PASS /
0 FAIL / 0 SKIP**, normal native exit0, elapsed8.16s; own test process отсутствует.
Все discovered case names сопоставлены TRX; каждый требуемый family непустой.
Skips считались по UnitTestResult, дополнительно к Counters.notExecuted.
Full unfiltered suite здесь не запускался.

Private final TRX SHA256:
`4fe449691dda192e7a95c3870466e1fa93565296fde461bbfb4f2d7f97ee4950`.
WPF DLL SHA256:
`fe37556cda8c15a390cc5f01385c440bd2fadafb0099f3b2efc9ab1fd7747be7`.
Остальные output hashes — в receipt.

## Последовательный native GUI

Каждый acquire имел свежий fail-closed preflight; guards/ACL/supervisor не
менялись. Все три сценария выполнены последовательно под
`Global\DocView.AgentAB.StandLease`, с конечными step/overall deadlines.
First failure отсутствует; никакие прежние branch-local результаты не
перенесены на candidate. Нормальные actual exits и reusable stand подтверждены.

1. Штатный `Test-CompletedDialogs-Adaptation.ps1 -Mode after` с явными candidate
   SourceRepository/BinaryDirectory: **12/12 native AFTER PASS**, PID16296
   normal exit0; worker/probe/compiler descendants отсутствуют,
   ReusableStand=true. Deadline720s/step90s.9 actual hover tooltip phases:
   full caption lengths384–1043, wrapping, native work-area fit,
   maximum observed popup width574. Real Tab focus, lists/buttons bounds и
   доступность команд проверены. Просмотрены12 window PNG и2 popup PNG.
   HOST_SYNTHETIC/public ports, writes0. Historical BEFORE/31-state matrix не повторялись.
2. Штатный `Test-SearchOwnerCorrections.ps1` на candidate binaries:
   **3/3 PASS** — Membership actual close/release, DocumentWork user close и
   повторное открытие, owner shutdown с открытым final B FolderName child.
   PID7652 normal exit0, OwnExitProven=true, StandReleaseSuccess=true;
   deadline420s/step60s. Writes не выполнялись; child screenshot просмотрен.
3. Разрешённое заданием дополнение **2/2 PASS**: штатный AFTER проверяет положительную
   прокрутку summary, но не доказывает достижение его конца и конца review prompt.
   Новый read-only probe проверяет actual native Views с presentation-only
   caption3116, VerticalOffset==ScrollableHeight и последнюю строку внутри
   viewport. Summary412.45/412.45, text bottom63.65 при viewport66.65;
   prompt572.95/572.95, text bottom62 при viewport70. На обоих просмотренных PNG
   виден маркер «ПОСЛЕДНЯЯ СТРОКА». PID14796 normal exit0, own instance gone,
   StandReleaseSuccess=true; deadline180s/step60s. Это programmatic scroll на
   native HWND; keyboard scroll не заявляется.

Штатные tools source SHA = candidate. Validation-only supplement source/tool SHA
`4b7b60614ca5eb2e2a1dc18c6e2ae72a8aa2ed67`; focused whitespace format и verify
exit0, PowerShell parser errors0. Для запуска byte-identical copies двух файлов
помещены в ignored `tools/validation/merge-candidate/bin/native-text` внутри
candidate, без изменения frozen source. Build fixture — также ignored bin.
Неизменённый UI launcher ожидает Debug path: fresh candidate Release UIAutomation
files скопированы туда byte-identically; DLL hash проверен, старые binaries не использовались.

Private artifacts, только safe hashes в Git:

- `%TEMP%/docview-mpre02-build-5f881010afa546f7b5a5bc17c02148eb`;
- `%TEMP%/docview-mpre02-affected-49d64e79d8cd42eebf10c75efa5a461d`;
- `%TEMP%/docview-mpre02-native-after-429042ea0e5b453289d7c5ecf9789431`;
- `%TEMP%/docview-mpre02-owner-child-4710edd44fe949d4a77aa94398f31ef4`;
- `%TEMP%/docview-mpre02-last-line-806d3efe2c5c4f76939e3071d1a4ef97`.

## Доставка и оставшиеся gates

Основная пользовательская копия сохранена на `codex/docview-rewrite` по его
прямой команде. Untracked DocumentEditingHostService.cs сохранён без чтения/
изменения; исходный SHA256 совпал. Отчёт/receipt и два validation-only tool
публикуются обычным push только существующей `codex/agent-a-development` через
отдельный worktree. Integration/B/main, tags, submodules и история не меняются;
новых рабочих веток не создано. PNG/embedded images/архивы не коммитятся.

Координатор может review этот SUCCESS и публиковать проверенный merge. После
публикации требуется отдельное MERGE-VAL-02 на exact integration SHA с полным
набором тестов; MERGE-PRE-02 его не заменяет. F06, real catalog-worker cold read,
production/SQL2008R2/native transport/B14/browser/high-DPI/matched legacy runtime
остаются прежними отдельными gates. Нового большого этапа этот handoff не открывает.
