# A-DEV-03 — проверки главного workspace

Задание: [main workspace completion](../tasks/agent-a-main-workspace-completion.md).
Рабочая база координатора `0bc2f64bcd0a09b15d8fada1c49af8126b9d62da`.
Первичная реализация `82b9f43`; full-suite / connected-GUI tested source
**`71803e4ee650ec502c5cfc528a355b6eef673b91`**. Final candidate
**`6dd77499e052091cad5fe252cca82b6c6b43beef`** добавляет лишь WPF document-row
MinHeight160 и BoundsOnly ветку own GUI script. На нём повторён только затронутый
GUI-сценарий. Это отчёт исполнителя, не независимая приёмка.

## Область и причины изменений

S05: source `MainWindow.Layout.cs:AddSplitter` выбирал PreviousAndNext рядом с
нулевой скрытой колонкой сообщений. Поэтому document/tree splitter мог менять
не целевую document/list track. Новый пассивный `WorkspacePanelSplitter` получает
явные пары 0/4 либо 2/4 и 0/2. Drag считает смещение относительно неподвижного
owning Grid; keyboard стрелки/Shift и Escape используют ту же границу владения.
Сохраняется только названный завершённый gesture, после WPF arrange; capture
coalesced, один bounded local save owner, последний pending capture flush на close.

`WorkspaceViewportLayout` отдельно рассчитывает временное размещение fixed
tracks в малом viewport. Layout preferences не меняются от resize: большие
ручные размеры восстанавливаются после maximize. Для minimum оставлены места
дерева/списка/сообщений и панели image controls. Неизменяемый local JSON contract,
SQL, серверные write targets и stored procedures не менялись.

S01: существующие page/zoom/rotate/copy/edit/stamp/DSP actions имеют компактные
иконки, прежние predicates/IDs и короткие tooltips. Variant strip сохраняет 36
DIP: уменьшение до 28 обрезало caption при горизонтальном scrollbar в minimum.
Thumbnail visibility — window-local portable command; скрытие отзывает ленивый
viewport, не включает full-page cache. Подписи используют прежний controller,
action group может переноситься в узком viewer. Legacy conversation tree имеет
source reference, но завершённого current conversation contract нет: fake UI
не добавлялся. Production web/browser/native gates сохраняются.

S02/S03: sender/time и recipients/body остаются source-shaped readonly cells,
virtualized message list прокручивается по пикселям; pager компактный, counter
показывает фактический диапазон. Minimum message track 64 DIP вместо source-like
48, minimum list container 80 DIP оставляет header, строку и paging. Длинное
сообщение в тесной области читается прокруткой, целый текст не обязан одновременно
помещаться в minimum. Toolbar.NewWindow/menu/Ctrl+W и Properties menu/toolbar
используют свои единые portable commands. Недоступные команды не активированы.

Startup теперь имеет один owned Task, cancellation/observed shutdown, последовательные
preferences/session/work/pins reads и явный Initializing admission. Исторические
F06/cold-read failures этим автоматически не объявляются исправленными: причина
не была детерминированно воспроизведена. Ошибка dependency не оставляет Refresh
навсегда выключенным. Права owner/delegated/shared не ослаблялись.

## Source reference и visual inspection

Legacy readonly HEAD `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`, Document gitlink
`cde65781b44a50b6abeef150baec2e23688e6cbd`, ImageEditor
`8e6c4548e66ddbacf6d53a8b7fdf020c3d6f46a2`. Изучены CP1251
`MainFormDialog.cs:SetInfoPlace`, `.Designer.cs` split containers/flow toolbar,
`Document/Controls/DocControl.cs` variant/signature/conversation composition,
`DocumentImageEditorControl.cs` navigation/thumbnail toolbar. DIV-052 сохраняется.

Pinned B evidence/source `9d00a6470a7f5e92ef61c0bdb134639611c61c76` изучены readonly.
Просмотрены B work-minimum и messages0 PNG; reference native splitter receipt
сохранил fraction .25. В новый Git не импортированы B screenshots/views.
Пять transferred blobs сначала сверены с coordinator manifest; shared helper
не меняется. Все 42 frozen B view paths, Persistence/DataAccess и seven output
roots Б остаются неизменны.

Actual final screenshots просмотрены: selected work, message list/side/bottom,
minimum selected и minimum messages0/1/2, reopened manual profile, Catalog/Found;
SQL signatures/clean inline editor и Properties menu/toolbar. Raw evidence в
`%TEMP%/docview-main-workspace-e25a0dc0f7a24008b50170c5e95b5df2`, вне Git.
Matched legacy runtime и higher-DPI matrix отсутствуют: **SOURCE_REFERENCE_ONLY**.
Current monitor viewport 2560×1440, historical B screenshots — 1920 context.

## Выполненные проверки

Focused `dotnet format --no-restore --include ...` и `--verify-no-changes`;
Release solution build: 0 warnings/errors, final build 6.45 s. Scripts UTF8 BOM,
PowerShell parse без ошибок. Шесть новых meaningful cases:
startup/owner admission, typed-card child command, window-local thumbnail state,
busy load, minimum fitting/restore и hidden-track release. Никаких тестов на
каждый пиксель/константу, parameter Cartesian GUI matrix или новых dependency.

`workspace-targeted-final-1`: **50/50 PASS**, 0 failures/skips, actual normal
native exit0, 6.46 s. Preliminary `workspace-targeted-1` 48/48 — другой source,
не складывается в unique final test count.

Final `workspace-connected-final-2`: **PASS**, actual normal root exits `[0,0]`;
один связный сценарий, не сумма повторённых checkpoints. Work → Catalog →
реальный code search → Found, независимое document window и cleared selection;
page/rotation/zoom/variants/thumbnail toggle, explicit simulated copy event,
message paging 1–100/101–125; owner SharedAccess cancel/reopen и delegated denial.
All five native drags, message placements/hidden, minimum fitting, maximize/restore,
close/reopen с реальным профилем. Independent supervisor: unchanged 360/35 sec.

| Измерение | До → после |
| --- | --- |
| Document splitter, navigation width | 638 → 758 |
| Tree splitter, tree height | 183 → 228 |
| List message body height | 46 → 126 |
| Side message width | 160 → 270 |
| Bottom message body height | 102 → 172 |
| Native normal/minimum | 1032×530 / 720×430, IsZoomed=false |
| Native repeated maximize/restore | 2576×1408 true / 720×430 false |

Saved manual intent: fraction `.29702194357366773`, tree228, list144, side270,
bottom190. Hidden/temporary minimum не перезаписали эти значения; reopen измеряет
real child/pager extents, не отсутствующий DockPanel peer. Initial fraction .25
и maximized проверены до manual drag. At minimum list/message bounds остаются
в owned native window, image viewport ненулевой, current page сохранена.

Final `workspace-properties-final-2`: **PASS**, unchanged exact original fixture
guard **ADMITTED**. Existing document125; menu/toolbar, empty/cleared/dialog
predicates, cancel/reopen и retained selection, existing signature surface и clean
inline editor вход/выход. Actual root0 и decoder0. Собственные diagnostic queries
только SELECT; reseed/ACL/credentials не менялись, metadata row125 сравнена целиком
до/после. Existing application initialization contracts не переписывались.
Supervisor unchanged 240/35 sec. Preliminary properties-final-1 также сохранён.

Один full unfiltered SQL/save opt-in итоговый gate `workspace-full-final-1`:
**2141/2141 PASS**, failed/not-executed/skips0, actual native0,
NormalExit=true, FullUnfiltered=true, 769.41 s; UTC19:10:49–19:23:39.
Source71803e4. `workspace-discovery-final-1`: native0,2.45 s,2115definitions;
TRX имеет2115 distinct definition/test IDs и2141results. Три существующих deferred
theories MissingMalformedOrOversizeProjectionNeverFallsBackToRawText,
MalformedReceiptAfterWriteRemainsUnknownWithoutIdentityOrReplay и
MalformedMaskNeverGrantsRights дали7/12/10 cases вместо трёх discovery slots:
2115+(7-1)+(12-1)+(10-1)=2141. Unique discovery display strings2102 из-за
существующих повторяющихся captions; это не число definitions или exclusion.
Все шесть новых MainWorkspaceCompletionTests выполнены. A-DEV-02 GUI14 не повторялся.

После full source-аудит обнаружил крайний случай: actual document row не имела
live minimum, хотя fitter резервировал160 DIP. Final6dd7749 согласует эти
границы. `workspace-bounds-final-1` / `-BoundsOnly`: **PASS**, normal root0;
native bottom drag dy=-1106, actual body102→1114, ненулевой image viewport и
видимые compact controls; native minimum720×430 и close сохраняют manual
bottom1132.04. Viewed `bounded-extreme-bottom-drag.png` и
`bounded-minimum-after-extreme-drag.png`. Не заявляется runtime-reproduction
старого product bug до правки: находка source-backed, final граница проверена GUI.
Release build и focused format/verify проходят; полный набор на6dd7749 не повторён.
Git diff71803e4..6dd7749 содержит ровно MainWindow.Layout.cs и own Test-MainWorkspace.ps1.
Core/Domain/Application/Persistence/test source blobs неизменны; binary rebuild
изменил managed fingerprints, byte-identical binary parity не заявлена.

## Команды и освобождение стенда

Из корня репозитория, каждый ArtifactDirectory — новый private TEMP subdirectory:

```powershell
dotnet build 'Архив документов.sln' -c Release --no-restore
& tools/validation/combined/Invoke-CombinedTests.ps1 -ArtifactDirectory $evidence -RunName workspace-full-final-1
& tools/validation/main-workspace/Test-MainWorkspace.ps1 -ArtifactDirectory (Join-Path $evidence 'workspace-connected-final-2')
& tools/validation/main-workspace/Test-WorkspacePropertiesReadOnly.ps1 -ArtifactDirectory (Join-Path $evidence 'workspace-properties-final-2')
& tools/validation/main-workspace/Test-MainWorkspace.ps1 -BoundsOnly -ArtifactDirectory (Join-Path $evidence 'workspace-bounds-final-1')
```

Supervisor full: SQL/save opt-ins1, no filter, --no-build/--no-restore,
parent1860 s, blame hang300 s, real exit. Own GUI finite360/35 либо240/35 s,
driver/shared supervisor не ослаблялись. Existing raw TRX/receipts не перезаписывать.
Final release2026-10-06T19:29:11Z: процессов DocView/testhost0,140/140 source
archive files идентичны по составу/SHA256; существующая SQL row125 unchanged.
Private final manifests2/3 сохраняют fingerprints до/после narrow rebuild;
discovery reconciliation и release receipt сохранены там же. Docs-only report
не требует новых runtime runs. Historical failures ниже сохраняются независимо
от этих PASS; publication/report SHA фиксируется отдельно в handoff/publication.

## Первые ошибки и пределы выводов

Все исходные receipts оставлены отдельно, ни один FAIL не переименован в PASS:

- `workspace-connected-1`: own script передал screen coordinates в driver,
  принимающий offsets от native outer HWND. На maximized frame origin(-8,-8)
  это промах по 8-DIP splitter. Исправлен перевод координат, driver/assertion не менялись.
- `workspace-connected-2`: ошибочное предположение, что simulator уже заполнил
  Found. Source/current status подтвердили пустой результат; добавлен реальный
  существующий code search, без fixture write в SQL.
- `workspace-connected-3`: Messages.Pane — DockPanel без UIA peer; измеряется
  union существующих list/pager children, не fake element.
- `workspace-connected-final-1`: counter TextBlock центрирован на 3 DIP ниже
  полной 18-DIP pager row. Исправлена геометрия измерения по actual pager Button.
  Numeric tolerance2 и сохранённые размеры не ослаблены.
- Просмотр minimum screenshot выявил caption clipping и вытеснение слишком
  большими fixed panels. Product fixes: readable variant height и separate
  viewport fitting/manual intent; итоговые pure tests и GUI minimum проходят.

S04 historical repeat-maximize failure **OPEN / NOT REPRODUCED**. Current diagnostic
и final native cycle PASS после ожидания native Normal перед Resize; это корректный
конечный protocol ввода, но не доказанная причина старого отказа. Отдельный native
SC_MAXIMIZE fallback не потребовался; его PASS не подменяет UIA assertion. Ранее Б
наблюдал отказ также при caption invocation. Monitor context отличается.

F06 original seven-membership-steps intermittent disabled Menu.SharedAccess и
catalog cold startup **OPEN / NOT REPRODUCED**. Current owner/delegated route и
actual catalog reads прошли; successful runs не доказывают закрытие baseline
flakiness. Initializing/source readiness improvement не приписывается этой причине.
Previous Properties guard0 не воспроизведён: current exact guard1, никаких credential
переключений/дополнительных разрешений для допуска не выполнялось.

Unavailable native save/scan/print/export, complete conversation, B14/browser,
production SQL2008R2, GPU/higher-DPI/legacy-runtime acceptance не заявляются.
