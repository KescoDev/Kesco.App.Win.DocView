# A-FORMS-UI-50 — scoped implementation and handoff

12.10.2026. Ветка `codex/agent-a-forms-ui-2026-10-12`. Итог **IMPLEMENTED_SCOPED_HANDOFF / PARTIAL_REAL_ACCEPTANCE**. Независимая реализация А и доступные focused проверки завершены; полная legacy/domain приёмка не заявлена. Публикация не назначена и не выполнялась. После ordinary push — остановка для review.

Product **624a395681937b1eacaa38e40238b5ff1b45da30**, tree **d1531d17a6b03bd128bd4c8c7c5607328fcf2b9d**. Предшествующие checkpoints: `41f4ac9370ab1e87488611f8ba3d3adc8cde5887`, `5bef897177765fbefd8ab8dc4670e5e4f45b0b55`. Task baseline `8b1832f3f1c735c121bb5319a9e088c21e20da5f`, own coordinator docs `3ef242b387322eb7a7432715a248e8c7e7212715` (fast-forward до product commits). Legacy read-only **cda8bc4eb27e7c72189ed40781b1d10cbebf1537**. Latest B handoff inspected at **65bd17202baab049b58a4ec9799bb747519ffe77**, B source не импортирован.

## Поимённые результаты

| ID | Реализация и фактическая проверка | Статус/остаток |
|---|---|---|
| L49-01 | Общий WPF class-handler для owned child windows: снимок foreground/последнего ввода/owner focus, один dispatcher-return после закрытия и async re-enable; отменённое закрытие переармируется; нет Topmost, AttachThreadInput, повторных попыток активации. Existing SourceSearchWindow adapter сохранён отдельно. | **PARTIAL**: focused probe завершён с `InteractiveChildForegroundUnavailable` до первого route assertion; реальные routes/Alt-Tab не проверены. |
| L49-02 | Admission ack отделён от main-document load; конечный main-document deadline40s вместо прежнего command deadline20s. Ready от Resize/Focus не завершает load. Exact native lifetime наблюдается после Loaded; transport EOF, requested close, cancellation, process exit различимы. | **FIXTURE_PASS / REAL_PARTIAL**: load22106ms, настоящий SignalR WebSocket connect/reconnect+idle32s, working onload/button/input, actual main404, caller cancel, controlled own-host exit−1. Реальная проблемная форма отсутствует; причина исходного десятисекундного EOF неизвестна. |
| L49-03 | Legacy View.Tile-композиция ListView, 22 исходных icons, белая панель, compact captions/tooltips, виртуализируемая сетка и splitter с панелью подписей. | **SCOPED_GUI_PASS**:101 variants,3 realized при760/420px; actual screenshots просмотрены. Полная visual parity с legacy runtime не заявлена. |
| L49-04 | Compact scope title/image-vs-document, creator/editor/signatures rows, employee-for/actual actor links, SQL date semantics, legacy remove icon, conditional existing add/annul/remove routes. Employee links: existing dbo.URLs key60 + prefix/ID, owned native profile browser with cancel/drain. Existing signer message preferences preserved. | **SCOPED_GUI/TEST_PASS / DOMAIN_PARTIAL**:3 rows, image10→electronic document scope, employee1/2 routes,0 writes after cancelled commands; real profile fixture loaded/closed, close during load12ms. Нет production signature mutations или реального domain profile. |
| L49-05 | System/scanner folders входят в main workspace; tree directories only, full-path root, main file list; lazy100-item paging, watcher, nested folders, selection pin beyond first page, duplicate path reuse, keyboard refresh. Existing full editor/worker/dirty guards retained. | **SCOPED_GUI/TEST_PASS / PARTIAL**:29 actual main-window/Managed-worker checks; scanner-equivalent fixture. Native scanner configuration/UNC denied→restored/SingleInstance repeated CLI delivery не проверены. Safe local Save — явный оставшийся контрактный gate. |
| L49-06 | Read-only combo fit width/height/page, percent presets/entry; shared EditorDisplayGeometry для raster/PDF geometry and rotations. Buttons/Ctrl-wheel/field synchronized, invalid input retained safely, no pixel/DPI mutation. | **SCOPED_GUI/TEST_PASS / MATRIX_PARTIAL**: actual reusable content surface760/420,50%, unit raster/PDF/rotation calculations. Per-monitor DPI и полный main/separate/format/edit-view runtime matrix не выполнены. |
| L49-07 | Scope полностью у Б. | **NOT_OWNED** — TIFF/Wang/stamp acceptance не заявлена. |
| L49-08 | Native→bounded protocol DTO→OwnedBrowserProcess→common actual JSONL; correlated session/navigation/process identities, native errors/configuration, stderr drain, abort/exit initiators. | **SCOPED_JSONL_PASS / PARTIAL_NATIVE_FIELDS**: actual ScriptError, native404, lifecycle/exit recorded. MSHTML JS description/line/column/stack и resource HTTP status недоступны в этом hook; availability указана. SignalR server fixture evidence не выдаётся за универсальный production network observer. |
| L49-09 | Electronic IsLoading включает разрешение адреса+основную загрузку; local WPF/native cursor, native WM_SETCURSOR. После Loaded background SignalR не меняет busy. No independent Mouse.OverrideCursor reset. | **LOCAL_IMPLEMENTED / INTEGRATION_PENDING**: B common-arbiter composition patch подготовлен; параллельный DB/page/hovered child-HWND gate открыт до объединения. |

## Причинные изменения browser lifecycle

Раньше SendAsync использовал общий20s предел, пока LegacyHost удерживал Navigate до DocumentCompleted. Новый private protocol v2 подтверждает принятие навигации отдельно и связывает main-frame completion с NavigationId.40s finite loading deadline не превращает Resize Ready в Loaded,65s внешний startup supervision сохранён. Ошибка, смена контекста и закрытие отменяют/дренируют собственный процесс. Это изменение состояния и владения, а не blanket снятие deadlines.

Legacy native close перехватывается desktop owner; selection cookies/PageClosing читаются по прежнему контракту, JS→native bridge не добавлен. Fixture действительно пыталась выполнить `window.close`; host продолжил работать, **но native WindowClosing/WM_CLOSE event в этой fixture не был наблюдён**. Поэтому факт работы перехвата каждого native close не объявляется проверенным.

В процессе GUI-проверок исправлены две реальные ошибки: WinForms WebBrowser запрещает setter UseWaitCursor (теперь WM_SETCURSOR/IsLoading); dynamic Convert.ToString(COM DOM metadata мог оборвать DocumentCompleted до Loaded (теперь COM reflection и independent completion). Сохранён ScriptErrorsSuppressed=true. Managed HtmlWindow.Error не дал fixture event; native DOM onerror дал actual ScriptError с честным `NativeDomEventDescriptionLineUnavailable`, без выдуманных line/stack. Явно разделены HTTP status100…599 и прочие NativeErrorCode.

## Legacy mapping и визуал

Source mapping выполнен по legacy DocControl/varImageList ImageStream + enum, SignDocumentPanel, SystemNode/ScannerNode и URLsDALC.UsersURL60. Legacy runtime на реальном документе не запускался; source mapping не считается визуальным REAL_PASS.

- ImageStream safely экспортирован `Export-VariantIcons.ps1`: literal RLE/BMP, без BinaryFormatter;22 PNG + parity manifest. ImageRemove — literal GIF→PNG. Enum main/original/main-original/printed сохранён в mapping.
- Signatures: создатель/редактор, подпись за сотрудника/фактический сотрудник, дата и per-row remove, ссылки и conditional commands вместо большой таблицы с заголовками. SQL Unspecified DateTime не интерпретируется как UTC; только actual UTC переводится в local. Недостающие profile ошибки показываются в DisplayStatus.
- Folder root показывает полный путь, nested node — имя каталога, файлы находятся в main list. Shared.Roots скрыт по решению пользователя; fax scope не расширялся. Нет32-file artificial opened-history limit; first page100, явный Next, current selected metadata pin без перечисления всей папки.
- Screenshot760 показывает readable dates и compact controls;420 сохраняет splitter/scroll access, длинные captions имеют tooltip. Голубая thumbnail область принадлежит неизменённому B-owned control и не является результатом A panel-unification acceptance. Synthetic blank preview/source-detail unavailable на этих снимках ожидаем: fixture проверяет UI geometry, не codec performance.

## Проверки и точные receipts

[report.json](report.json) содержит actual absolute evidence paths, SHA256 receipts/screenshots/runtime components, результаты и cleanup. Сырые журналы/изображения остаются в собственном TEMP, в Git только summary/receipts.

- Release `dotnet build tools/validation/forms-ui-50/Proof/Forms50.Proof.csproj` + Browser.Host: PASS. Consistent Contracts/Wpf/LegacyHost/CEF bundle; native default fixture **Legacy**, actual documentMode11/compatCSS1Compat. CEF компилировался, CEF runtime NOT_RUN.
- FolderProof Release build: PASS. Exact WPF runtime hash **EB193F5EE3834C82799907E5FD24C70FC9787D0A221D3F6384FDA7C46501B033**; Managed worker **0DD3E2C1EDAA0D6906CD0A8199911C4E6DD5CC20CF96F5F818C9143644742039**. A не менял imaging source.
- Selected test filter из Invoke-Proof: **179/179 PASS**,0 failed. Protocol/lifecycle/cookies/origin negative regression/preview/employee routes/lazy signatures/local folders/dirty guards. Strict-origin test environment задан только дочернему test процессу; production defaults не изменены.
- Browser:8 scoped actual native cases PASS; slow22106ms,SignalR2 connections/32s idle, employee normal+pending-load close, page close attempt, main404, own unexpectedexit−1, caller cancel. Long polling/SSE **NOT_RUN**; local own fixture, не реальный domain.
- Folders:29 checks PASS:205 files+directory, bounded first page, paging/watcher, empty nested scanner equivalent; real main editor TIFF2pages/PDF2pages/PNG/JPEG/BMP; rotate/undo, Cancel file/folder, Discard→archive, missing/locked/changed source, duplicate path, close pending read. Original bytes unchanged. Watcher add GUI; rename/delete and beyond-page pin additionally unit tested.
- Visuals: actual reusable content surface,101 variants, visible scale50%,760/420px, signatures context/link/cancel checks PASS. Screenshots manually inspected.
- Focus: probe exit1, `InteractiveChildForegroundUnavailable`,0 successful cases. Wrapper exit normal, forced cleanup false, pipes drained, owned tree complete, mutex returned. **Это непрошедшая проверка, не положительное свидетельство focus fix.**

Source-кандидаты owned routes и непроверенные OK/Cancel/Escape/X/nested/Alt-Tab/async-return перечислены в [focus-inventory.json](focus-inventory.json). Список отражает исходники и автоматическое подключение общего adapter, не выполнение всех production окон.

Все вызовы используют `Invoke-Proof.ps1`, уникальный Local mutex, bounded supervisor, own process identities/descendants и finally release. Остальные final invocations exit0; все final receipts имеют NormalExit=true, ForcedCleanup=false, WholeTreeProven=true, PipesDrained=true, MutexReturned=true. Общая очередь/чужой stand lease не создавалась, чужие процессы не завершались.

## Оставшиеся gates и интеграция

[Exact integration request и patch](../../handoffs/agent-a-forms-ui-50/integration-request.md) адресуют B AttachLogger/page-scope API. Patch context check PASS против A source, **combined compile/runtime ещё не выполнены**. B moving ref не merged, B-owned DatabaseWaitCursor/Found/TIFF source не изменён.

1. Interactive foreground acceptance: OK/Cancel/Escape/X, nested owner, async disable/drain, intentional Alt-Tab, file/folder/native/profile and other production child routes. Common handler coverage — implementation, не actual route coverage.
2. Реальная проблемная domain web-form/package: initial error, JS failure, disappearance after load. Исходные10s EOF пока causally unresolved; triage прочитан, оригинальные приложенные raw журналы недоступны.
3. Combined B common cursor/logger integration и наведённый курсор над native HWND при nested/parallel DB/page scopes, A→B cancellation и close. Не выдавать подготовленный patch за проверенный общий runtime.
4. Safe local Save: существующий readonly external context не имеет безопасного source-identity-aware commit adapter для этой команды под ADR0007. Явный отказ сохранён, source не перезаписывается; export/output — отдельные существующие операции. Реальные scanner settings/UNC recovery/repeated SingleInstance delivery также отдельные acceptance gates.
5. Реальные signature mutations/profile URI/message preferences UI acceptance и per-monitor DPI/main-separate viewer matrix. Synthetic cancellation0writes/fixture browser не доказывают production SQL parity.
6. Resource404 действительно запрошен сервером fixture; actual per-resource status/JS stack недоступны MSHTML adapter. Не invent HTTP200 по DocumentCompleted, не вводить page-native bridge ради ложной полноты.
7. Protected export замечание прежнего review остаётся backlog, не исправлялось в этом scope; close122 DEFERRED_BY_USER_TIMEBOX/fax paused сохраняются. L49-07/B51 — отдельный B scope.

## Сохранённые ограничения

Protected host blob **abf9a00dd0f61be53ee2f8530d805368d6b83e76** verified только git metadata; source не открывался. Pre-existing untracked `DocumentEditingHostService.cs` и `tools/validation/merge-only-09/` сохранены. No AGENTS/START/state edits; no main/legacy/foreign ref writes, force/reset/clean/rebase, submodule/tag edits. SQL server-visible access patterns/default raw logs/DS registry-first/default Managed/cacheOFF/schemaOFF/SingleInstance/console semantics сохранены. Employee profile использует существующий URL reader/query, не новую таблицу/запись. Production DB/registry/ACL mutations и deployment отсутствуют. DIV178…181 фиксируют scoped decisions до изменения поведения.
