# Б57 — итог реализации, проверки и handoff

13.10.2026. **B_SCOPE_COMPLETE_FOR_REVIEW**, не production acceptance. Ветка `codex/agent-b-pdf-navigation-sql-57-2026-10-13`. Доступные owned исправления закончены; A-owned интеграция и реальные incidents выделены ниже. После отчёта — review координатора.

Product base: **9b1643a2680d313c4e9d768225d5fd3e19abceb1**, tree `13b3f6f04389a64a7066b821619cd9aecfa1da5c`.
Проверенный final product: **5492fb8cf341438897580a52f7d3b9c7057eda22**, tree **273abf1c4a9676241d436bb08b7e0053f0490d51**.
Checkpoints: `991a80bc` navigation/bitmaps/PDF diagnostics; `a998ed33` forms/URL/initial reads/overlays; `b145ef57` merge только coordinator docs `6e7efc2e`; `38dfd086` correct grid-aware proof; `5492fb8c` actual overlay publication fence. Coordinator updates `cb5b2457`, `bfa662f9`, `6e7efc2e` учтены. Integration/main/ветки А не менялись, moving refs А не импортированы.

## Статусы

| ID | Результат | Ограничение |
|---|---|---|
| B57-01 / R57-01 | **FIXED_SCOPED**. Requested page отдельно от committed frame; быстрый ввод coalesced/latest wins, selection не возвращается к старому кадру. Actual WPF routed arrows, Home/End/PageUp/PageDown, toolbar/number, editor Shift/Ctrl и source cancellation проверены. | Routed input; hardware foreground недоступен. Исходный пользовательский сеанс не воспроизводился. |
| B57-02 / R57-02 | **FIXED_WARM_VISUAL_AND_PROFILED**. Warm PageFrame публикуется до notification, обе lanes используют weak per-frame frozen BitmapSource reuse. Внутри бюджета SQL0/decode0/new bitmap0; cold PDF разбит на document/page/raster. | Cold PDF существенно не ускорился. Eviction разрешён, никаких бесконечных caches или retained PDF file handles. |
| B57-03 / R57-07 | **MEASURED_FIX_AND_SCOPED_AUDIT**. Initial opening10→8 actual SQL; сохранены final checks. Карта всех запрошенных типов actions/обязательных fresh reads — отдельный handoff. | Whole-app search/save/follow-up SQL runtime не измерен; production writes не выполнялись. Это не общий PASS всех SQL проекта. |
| B57-04 | **CORE_AND_DISPLAYED_WPF_API_PASS / UI_HANDOFF_REQUIRED**. Confirmed receipt имеет overlay-only notification; active page recomposed без thumbnail/source invalidation. Unit actual Remove и WPF pixel before/after проверены. | A должен подключить queue/main/child/pickers/dirty-editor route: [точный patch](../../handoffs/agent-b-57/stamp-removal-refresh.md). Текущий Program ещё передаёт generic mutation callback. |
| B57-05 | **LEGACY_NATIVE_ACTIONS_FIXED / LOCAL_FIXTURE_PASS**. Tab focus, input diagnostics, native bounded ppDisp popup с opener; кнопки, клавиатура, ссылки и POST в настоящем MSHTML HWND работают. | Причина отказа конкретной production формы **UNKNOWN**; hardware input и CEF runtime NOT_RUN. |
| B57-06 | **DIAGNOSTICS_AND_FAITHFUL_FIXTURE_PASS / REAL_NOT_VERIFIED**. WebSocket/long-polling connect, heartbeat, reconnect не выгружают view; close/cancel/unload/dispose/EOF/host exit различимы. | Фактический инициатор исчезновения production формы **UNKNOWN**. Связь с SignalR не доказана, отдельный speculative SignalR fix не заявлен. |
| B57-07 | **LEGACY_URL_PARITY_FIXED**. Initial GET template/order/duplicates/escaping, id/docview/NoSign и caller GUID исправлены по legacy; actual native GET parity main/separate fixture проверена. | Native URI canonicalization следует `new Uri` legacy; security origin/scheme/credentials limits сохранены. Реальная domain GET отдельно. |

R57-03…06 и A57 UI/tray/cursor/variants принадлежат А, не присваиваются этому отчёту. Общие publish/build файлы не менялись. Новое PUB-COMPOSITION-01 принято: четыре отдельные опции, без Runtime — системный .NET10 Desktop x64. Дистрибутив не публиковался; [browser handoff](../../handoffs/agent-b-57/publication-browser-components.md).

## Причины и исправления

**Navigation.** До исправления busy/status notification сверял ListBox с committed PageIndex, а новый GoToPage при IsBusy отбрасывался. Пин base в том же actual WPF proof: selected intent15 → committed1/selection1. После: intent15 → committed15/selection15. New target задаётся до первого busy notification, stale/cancellation-ignoring renderer не публикуется. Previous authorized pixels сохраняются только для того же источника; опасные actions по прежнему защищены busy guard. Programmatic reconciliation не вызывает новый пользовательский запрос. Editor extended selection не обрезается пассивным thumbnail completion. В grid Down перемещает фокус на ряд, поэтому Shift проверяется относительно фактического focused index, не фиксированного числа колонок.

**Warm visual reload.** Возврат к cached frame раньше создавал новую WPF bitmap и мог сначала показывать пустую recycled row. Теперь weak-key cache на lane сопоставляет именно PageFrame, без SQL и без повторной BGRA copy. Weak cache не держит вытесненные Core frames; lane Dispose/смена controller освобождает cache. ROI/detail cancellation больше не отменяет base-thumbnail demand. Authorization/source switch и реальные ревизии по прежнему сбрасывают неподходящие pixels.

**Initial SQL.** PrepareThumbnails уже читает page0/access/version и copies в том же cancellable request. Render заново читал обе записи до raster. `RenderPreparedInitialPageAsync` потребляет подготовленный source ровно один раз, только при том же catalog/context/metadata/page0/token. Другой token/контекст/каталог/страница, повторное потребление — обычный fresh путь. Final source/rotation/signatures/stamps reviews после render оставлены; изменение документа другим пользователем или revoked access отвергают результат. Sparse rotation map стал ConcurrentDictionary; chunk validation/batch gate прежние. Нет executor-wide SQL cache/dedup, schema/text/SP изменений.

**Stamp refresh.** Generic Document notification сейчас запускает full source reconciliation независимо от неизменности ImageId/ModifiedAt. Б добавил committed/removal scope в existing RefreshRequested, optional panel callback и typed additive notification, а также `RefreshOverlaysAsync`. Он обновляет composed full page/ROI authority через обычный catalog без сброса base thumbnails, сохраняет page/zoom/scroll и отвергает чужой/late source. Успех требует именно публикации данного rendition; отменённый refresh того же page не объявляет старый retained frame свежим. Ошибка после commit — «подпись изменена, обновление изображения не удалось», без повторного Remove. Uncertain receipt остаётся reconciliation. UI route А пока обязателен; actual dirty editor, отдельное окно и mixed queue runtime ещё не приняты.

**Forms.** Source-confirmed дефекты: unconditional NoSign через caller `showWebPanel=false`; нормализация/удаление исходных query keys и неверное `docview=2` в обычном empty-GUID separate path; inherited HwndHost TabIntoCore возвращал false; generic NewWindow handler отказывал native new context. Исправлены точный legacy URL, session subscription GUID, Tab focus и ppDisp popup. Popup допускается только из captured trusted HTTP origin, в тот же разрешённый origin, максимум2, nested denied, все owned popups освобождаются при host dispose. No external-browser-for-every-link, JS↔native bridge или отключения origin/cookie restrictions. Popup `window.opener` подтверждён; самостоятельное popup `window.close` не подтверждено — parent disposal cleanup подтверждён. [Microsoft NewWindow3 ppDisp contract](https://learn.microsoft.com/en-us/previous-versions/windows/internet-explorer/ie-developer/platform-apis/aa768288(v=vs.85)).

## Замеры: пять повторов, арифметическое среднее и максимум

Полные [samples.csv](samples.csv), [timing-summary.csv](timing-summary.csv), [query-inventory.csv](query-inventory.csv), [идентичности evidence](evidence-identities.json). Каждый route/format/phase содержит ровно5 samples; все Ready=true. Before/after проходят одним final proof source, SourceRoot различается. Cold означает новый клиентский controller/cache, **не** сброс OS/SQL/file cache. Замеры выполнялись последовательно, но иные процессы на машине не блокировались.

Actual WPF rows/lanes и Core viewport queue; timing группы — awaited Core + projection существующих WPF PageItem + layout, не физическое время drag/scroll полного MainWindow. Generated corpus96page PDF/TIF, реальный PDF из additional_corpus (10MB), FONT72.TIF (одна страница: clear→return вместо scroll-away). Viewer и imported-editor routes используют настоящие worker/source geometry; editor fixture не читает SQL.

| Corpus PDF,4 видимых pages | Before Managed mean/max ms | After Managed mean/max ms | After Native mean/max ms |
|---|---:|---:|---:|
| Viewer cold | 549.805 /563.017 | 547.465 /557.898 | 571.341 /625.483 |
| Viewer warm return | 1.463 /1.944 | 1.142 /1.770 | 1.279 /2.380 |
| Editor cold | 581.410 /660.911 | 573.524 /617.536 | 548.379 /602.693 |
| Editor warm return | 2.547 /3.345 | 1.818 /2.378 | 1.800 /2.795 |

На пяти warm returns before создавал20 bitmaps, after0. SQL/decode0 до и после: подтверждённая причина визуального повторного появления — binding/allocation, не обязательное новое чтение PDF. PDF decode у обоих TIFF backends — PDFium. Baseline не имел codec phase counters: его PdfOpens=0 означает **unavailable**, не доказанное отсутствие opens. After cold:20 actual document opens на20 страниц, warm0. Managed corpus group mean: viewer document open6.735ms + page open1.076ms + raster309.290ms; editor7.083 +1.179 +325.465ms. Остальная wall duration включает worker startup/IPC/managed projection/layout, не приписана автоматически WPF. Document open около1.2% group wall; retained document handle/cache ради этого не вводился, file-writer/source-integrity contract не ослаблен. Persistent editor thumbnail worker уже был в78898433 — здесь повторно не заявлен новым fix.

TIFF generated cold mean viewer308.603→297.281ms, editor298.296→300.747ms: заметная регрессия не обнаружена; не сравнение libtiff backends. Warm TIFF0/0/0 также подтверждён. Beyond-budget контроль вытесняет первые pages и выполняет4 повторных decode при возврате. Например real corpus PDF eviction return mean340.353ms viewer/339.707ms editor; это допустимый cold miss, не broken warm cache.

Core cache сохраняет16MiB/64entries, observed maximum16,631,040bytes меньше16MiB. WPF copies имеют отдельную память: в CSV есть process working/peak sets, они **не** считаются Core cache bytes. Presentation peak: before Managed248.027MiB, after Managed254.297MiB, after Native252.469MiB. Working set включает другие живые WPF/full-page/provider/GC allocations; это не тест steady-state общего процесса. Worker bounded job/process lifetime и существующие512MiB пределы сохранены; отдельный actual peak всех workers здесь **не измерен**, общий RSS не объявлен ограниченным16MiB. После каждой fixture renderer/owner/controller/projections disposed.

### Actual readonly SQL стенда

DS_doc получен существующим registry-first resolver, без вывода credentials. 119/121/122 оказались **TIF**, не PDF. Среднее/максимум из5; исполнение instrumented центральным executor, successful admissions сверены с actual execution totals.

| Документ/phase | Before Managed mean/max ms | After Managed mean/max ms | After Native mean/max ms | SQL на одну phase before→after |
|---|---:|---:|---:|---:|
|119 image load|519.285 /1150.662|516.166 /1079.663|469.299 /1010.262|10→8|
|121 image load|445.380 /491.644|438.077 /446.925|434.502 /461.890|10→8|
|122 image load|855.586 /1665.892|616.179 /692.781|524.102 /538.547|10→8|
|119 next page|82.524 /87.418|76.300 /86.250|81.598 /85.305|7→7|
|121 next page|168.312 /180.631|162.694 /167.131|166.756 /178.193|7→7|
|122 next page|668.228 /1574.795|236.833 /254.285|207.302 /218.100|7→7|

Не приписывать всю разницу122 product fix: before SQL mean429.4ms на next page, after21.6ms; число SQL там не менялось, существенная часть разброса среды. Initial SQL count10→8 доказан независимо от времени. Inventory all15 openings: Catalog15, Copies45→30, ImagePage75→60; Signatures75 и Stamp.Page60 сохранены, rotations20. Warm return/resize actual SQL0. Полная карта и mandatory reads: [sql-action-map](../../handoffs/agent-b-57/sql-action-map.md). Query hashes не содержат сырой SQL/параметры, hash groups не служат dedup keys.

Provided historical122 log `publish/DocView-Native-UI13-b1a8fcf8/logs/2026-10-13/b8fc415e0de245d7b140af9fcf5d10c3/docview.jsonl` при final review отсутствует; исчезновение/падения старой сборки не объявлены воспроизведёнными. Новые доступные readonly timings не являются production acceptance обычного оператора.

## Legacy GET parity

Legacy root **cda8bc4eb27e7c72189ed40781b1d10cbebf1537**, Kesco.Lib.Win.Document **cde65781b44a50b6abeef150baec2e23688e6cbd**. Read-only `Controls/DocControl.cs:5643–5695`, Subscribe generation `:4864`; источник согласован с pinned baseline задания. Без legacy/submodule/registry изменений.

| Элемент | Legacy и новый контракт |
|---|---|
|Template|ТипыДокументов.URL; только null/empty → SettingsURL. Whitespace не считается отсутствующим URL.|
|`id`|Регистр точно lower-case, текущий integer DocumentId; `id=` ищется case-sensitive и заменяется **во всех** совпадениях, если IndexOf>0. Existing values/дубли сохраняются ровно как legacy string.Replace, без dedup/удаления.|
|`docview`|Subscribe GUID D (lower-case), GUID создаётся при refresh content lifetime, не при каждом page/zoom. Empty Guid →`1` и в main, и в separate normal branch; legacy`2` только exceptional catch, который новый validated string path не достигает.|
|`NoSign`|`1` добавляется только при !showWebPanel || !hasImage. Выбранный электронный view передаёт showWebPanel=true, существующие image facts — из authorized metadata.|
|Query separators|Если шаблон уже содержит `?` с IndexOf>0, добавляется `&`, иначе `?`; оригинальный query order/duplicate keys/регистр сохраняются.|
|Encoding/fragment|Исходные `+`, `%2B`, `%20`, fragment сохраняются при legacy string construction; перед GET обе стороны используют Uri. Параметры после fragment могут остаться fragment, как в legacy; не заменены новым canonical query builder.|
|Safety|HTTP/HTTPS, отсутствие embedded credentials, заданные limits и текущий origin policy сохранены. Domain credentials/Windows auth/cookie/startup identity берутся из existing host, не добавляются новыми GET parameters.|

Six template cases × GUID/main/hasImage/panel combinations проверяются literal legacy oracle; отдельная regression actual ViewModel проверяет subscription GUID и отсутствие ошибочного NoSign. Actual MSHTML initial GET main/separate совпал с resolved URI query. NoSign не создаёт SQL subscription/authorization; локальный GUID — legacy view identity.

## Form lifecycle и диагностика

Final forms proof — actual WPF embedded LegacyHost/MSHTML, file version11.00.26100.8875; SDK10.0.401/.NET10 x64. Engine configuration/document-mode доступны в existing JSONL. Server — собственный ASP.NET Core SignalR JSON fixture, не неизвестная production legacy версия. WebSocket и HTTP long polling имеют connections/несколько heartbeat/reconnect; SSE/EventSource в этом MSHTML недоступен.14 heartbeat,6 activation receipts,2 links,2 POST,2 popups/opener receipts. Main and separate fixtures, source transition/Dispose/cancel/expected EOF/ProcessExit, script error и HTTP404 различимы в фактическом JSONL.

Windows SendInput foreground admission не получен; кнопки/клавиатура проверены **posted native mouse/keyboard messages в owned HWND**, не DOM.click и не hardware. WPF navigation — routed events с calling-thread modifier state, восстановленным finally ([SetKeyboardState](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setkeyboardstate)). Не менять общий desktop input/реестр ради proof.

Native/WPF lifecycle logs добавлены для Loaded/Unloaded/Destroy/Detach/Dispose, selected view generation/subscription/context, requested focus, native input/DOM click receipt, popup navigation/script error, close/cancel reason, actual host exit и expected/unexpected EOF. Click/keydown лог не содержит набранных значений/содержимого формы; bounded receipts. Existing sink/retention/raw policy/secret protections не менялись. SignalR-specific handshake и resource body/JS stack engine не всегда предоставляет — unavailable, не выдуманы. По production log определять caller lifecycle vs native close vs crash, а не выводить причину из самого EOF или совпадения с connect.

Popup self-close остаётся неподтверждённым; ожидание cookie-return сторонней production формы проверять отдельно. Реальные EWS/устройства/публикация сейчас вне этого proof, ранее USER_DEFERRED сохраняется.

## Проверки и воспроизведение

- Final product5492fb8c: **Managed239/239 и Native239/239**,0fail/0skip, focused filter, не Full. Покрыты latest intent/cancel, initial reuse/fallback/revocation/revision, stamps/signatures/uncertain/overlay source switch/same-page supersession, lazy forms/navigation/URL, ROI/editor/thumbnail retry/sql56/annotation contracts.
- Final actual WPF + profile:315 samples/50 checks на каждый backend; baseline315 samples/44 checks, включая зафиксированный legacy rollback result (Passed=false именно этой observation, ожидаемый before defect). Все after checks passed, samples Ready=true; displayed WPF stamp pixels255→0 без F5, input textbox arrows не меняют page; base thumbnail frame identity сохранён.
- Отдельный ранее расширенный Native targeted run:171passed/1failed/1skip из173. `RepresentativeMarkedPdfRetainsRealBoundedWorkerCountersAndReadableImages` ожидал1 PDF image XObject, получил4. **То же failure воспроизведено на exact base9b1643a2**. Writer/export не менялся, unrelated test не ослаблен; это отдельный coordinator finding, не скрыт за239 PASS. Имя skip минимальный console summary не зафиксировал; не причислен к final focused result.
- Real-domain problematic form, actual hardware foreground, CEF engine, source SQL mutation/save, integrated A UI stamp route и dirty draft acceptance **NOT_RUN**. До них отсутствие падения synthetic/local fixture не является окончательной приёмкой пользовательского incident.

Запуск: `tools/validation/pdf-navigation-sql-57/Invoke-Proof.ps1` с `-Backend Managed|Native`, optional `-Sql`, `-CorpusPdf`, `-CorpusTif`, unique `-EvidenceRoot`. `-Forms -DesktopInput` — отдельный finite native fixture. Перед анализом проверить proof.Passed, все Samples.Ready и release.Released; raw документы/JSONL оставить вне Git. `Summarize-Proof.ps1` принимает BaselineRoot/ManagedRoot/NativeRoot/OutputRoot, проверяет по5 samples, ready/release и совпадение SQL admissions/executions; выпускает arithmetic mean/max CSV. Build одного backend/shared output выполнять последовательно.

Exact evidence roots: `C:\docView_migration\artifacts\B57-Before-Managed-FinalPinned`, `B57-After-Managed-FinalPinned`, `B57-After-Native-Pinned`, `B57-Forms-FinalPinned`; все version receipts привязаны к base либо final product выше. Ранее R1…R11 являются intermediate evidence, не заменяют final pin. Финальные test logs `b57-final-tests-Managed.txt`, `b57-final-tests-Native.txt`; baseline XObject reproduction `b57-baseline-marked-pdf-test.txt`.

Own supervisor finite, finally release и identity PID/starttime/session проверяются; чужие процессы/данные не удалялись, общего guard нет. Protected DocumentEditingHostService не читался/не изменялся/не хешировался; untracked experiments сохранён. CacheOFF/default Managed, central SQL120, DatabaseAwareDeadline и SQL server contracts сохранены. Новых прав, DDL, registry/ACL/server mutations не было.

Final [cleanup.json](cleanup.json): все4 proof releases true, own main/worker/browser descendants0 по exact evidence executable roots; собственный clean pinned baseline worktree удалён без force после проверки absolute target. Raw evidence оставлено для review. **STAND_RELEASED** относится только к своим завершённым процессам, общей блокировки не было.

## Передать координатору

1. Принять independent B pin и передать А exact stamp-only queue patch, затем проверить интегрированный main/separate/picker/dirty-editor и panel wait. Б не ждёт другой ветки и не пишет A files.
2. Для B57-05/06 собрать новую real-domain JSONL одной сборки всех browser binaries; определить actual script/navigation/lifetime cause. Не считать SignalR гипотезу установленной. Default engine и неотвечающие production actions проверить независимо от local fixture.
3. Cold PDF raster и startup/IPC остаются главными measured cost, document reopen малая часть. Дальнейшее native libtiff сравнение и общий профиль — отдельная задача после review, не ложный итог этого пакета.
4. Unrelated native PDF XObject duplication baseline finding передать владельцу writer отдельно. Не смешивать с B57 navigation/thumbnail defect.
