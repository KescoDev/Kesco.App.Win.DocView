# MERGE-ONLY-07 — PASS_MERGE_ONLY

Проверка завершена 10.10.2026 в Windows/RDP Session 2, в `C:\docView_migration\docView`, ветка `codex/docview-rewrite`. **Все обязательные affected build/tests/actual WPF проверки выполнены; причинно подтверждённых и оставшихся ошибок merge: 0. Product corrections не потребовались.** Это scoped проверка объединения, не production/B19/B20 acceptance.

## Точный источник и сохранность

- Product merge / final product: `bd56399b5ae19471bdf5305dbc56835c324471af`, tree `1330ba39e53aeb03f045665851c1f13ae5ec00ed`.
- Реально собранный tracked checkout: `9698ca11dff2456ad5b19c7dfb11184d03372322`, tree `791be16217a5d59bd57d9920dd79ed6544244cf6`. Дельта после product merge состоит только из AGENTS/tasks/review/state документов; `src`, tests и прежние tools совпадают с product pin.
- Merge parents: прежняя integration `410b6e241a2a73076e0e2eb3d80287f08039d137`, А `dbc8facd488751cb6fe89e33a83f72b9de535f17`, Б `504e35363f75c12ce795ec46d19db3c4b3dba624`. Product pins родителей: А `fb320672637bb44211845433a948ff0989b4e42f`, Б `1ebf65f184f31bc1d8ebb5042e13c8bd3b9ff127`.
- Новое изменение только в validation tools: конечная owned-process обёртка `tools/validation/merge-only-2026-10-10/Invoke-Merge07Proof.ps1` для существующих probes. Исходники probes/product/Guard не менялись. Отчёт JSON содержит manifest реально используемых бинарников и хэши частных receipts.
- По первоначальному поручению был создан отдельный worktree и там успешно выполнен build. После уточнения пользователя integration branch освобождена через detach того worktree и переключена **в этом основном каталоге**; здесь выполнен отдельный build и все последующие проверки. Этот повтор нужен из-за смены каталога бинарников, не повторения тестовой матрицы.
- Корневой untracked пользовательский `DocumentEditingHostService.cs` остался на месте: не читался, не импортировался, не менялся и не включён в commit. Нет reset/clean/force/rebase, публикации пакета, изменений legacy/submodules/shared registry/DIV/state.

## Сборка и адресные тесты

Release managed WPF build: **PASS**, 0 ошибок, одно прежнее предупреждение CS4014 в `MainWindow.MessageNotifications.cs:73` (deferred Dispatcher callback), уже раскрытое в handoff А. Targeted test build сохраняет прежние platform warnings. Дополнительные необходимые proof projects собраны; для существующего native print proof отдельно собран Debug/win-x64 imaging worker обычным `dotnet build`, без publish. Таймауты не увеличивались.

**80 адресных существующих тестов: 80 passed, 0 failed, 0 skipped.** Не запускались full suite, прежние 299+181 cases, PDF/UNC/DPI матрицы или performance benchmark. Полные имена выбранных тестов и SHA256 TRX сохранены в JSON.

| Обязательный seam | Источник / проверка | Результат |
| --- | --- | --- |
| Независимые DS roles, provider diagnostics, сохранение исключения и подавление внешнего SQL-дубля | RuntimeDatabaseRolesTests, SqlProducerDiagnosticTests; RuntimeDatabaseRoles → SqlDatabaseExecutor.Diagnostics → SqlDiagnosticSession → JsonFileLoggerProvider | PASS; актуальные ошибки остаются доступны потребителю, voluntary cancellation не диагностируется, ordinary/mixed errors не подавлены |
| Original Unknown/receipt и отсутствие повторного dispatch | Выбранные NativeArchiveMutationTests / NativeImageDeletionTests / NativeCompletionTests; native boundaries и защищённый journal | PASS; потеря ответа и отказ хранения сохраняют fenced Unknown/recovery, explicit continuation не повторяет content dispatch |
| Preferences/load order/current context/cancellation | WorkspaceLoadOrderTests, SharedSourceSelectionTests, selected DocumentLoadPreferenceTests, WorkflowSettingsOwnershipTests | PASS; отменённая старая фаза не стартует вторую, независимые roots/owned settings сохраняют current context |
| Reused child/form route и optional post-save failure | CommittedFormRouteTests плюс actual native form proof | PASS; fresh route facts/rights, dirty browser reuse, late helper exit, unchanged committed save, parent cancellation/drain |
| Constructors/call sites и подтверждённые message/mailing captures | Общий WPF build и source check Program → NativeDocumentSaveDesktop → DocumentSaveNativeActions/DocumentSaveDesktopActions | PASS; один Documents executor с общим session, confirmed PersonMessage/PersonalSort, existing original actions; отсутствующий MessageOnEndSign consumer не включён |
| Startup switches / print worker framing | NativePrintAdmissionTests, LegacyLaunchChoiceTests, actual legacy/IPC entries и actual EForm worker proof | PASS; defaults/capability guards сохранены, bounded native protocol и controlled rendering/cancellation совместимы |

## Actual Windows/WPF проверки общей версии

Все probes загружали одну и ту же общую `DocView.Presentation.Wpf.dll` SHA256 **`123701512A943DC010B9DE240817287C2CDAC702E712D2C3A1DF7310A82D6A7A`**; copies в runtime/PostSave/EForm probe dirs сверены. Apphost `DocView.exe` SHA256 **`C9A5D7B3E974EC4007DB06B7E15BA2544C8A48B7D393A0EC24B960EC189887FE`**. Это newly built combined binaries, не переименованные evidence родителей.

| Case | Что реально выполнено | Результат и предел |
| --- | --- | --- |
| ActualEntry | Actual DocView.exe, splash first paint перед configuration, settings Cancel, RU/EN/ET, main page2 и собственный child page1, child thumbnails/info grid, возврат main navigation после child drain, maximize/restore и normal exit | PASS, 18 checks, native96 DPI, explicit demo ports; настройки/визуал не доказывают native domain |
| ActualReadiness | Actual DocView.exe: read-only → full-access shared source → owner, существующий grant dialog read/close, переход в Work/Catalog и contained grid | PASS, 4 checks, native96 DPI, no account/SQL writes; исходный native-domain failure не выдаётся за воспроизведённый |
| ActualCancel | Закрытие настоящего splash HWND во время запуска | PASS, exit0, без искусственной startup delay |
| ActualError | Controlled invalid startup configuration настоящего DocView.exe, реальное closable Startup.Error окно | PASS, exit1 у приложения, exit0 у проверяющего probe |
| NativeSql | Real SqlClient metadata SELECT1 для DS_doc/DS_user/DS_person, controlled conversion failure/timeout/cancel → compiled общий diagnostic session/log/presenter | PASS, 14 checks, 6 admissions; hidden pending/resume, monotonic29/30s, disabled UI still logs, logger drain. Оригинальный DatabaseFailureException/read outcome сохранён. Presenter owner — controlled WPF Window, не native domain. Только read-only SQL, no workstation discovery, DS_buh не запрашивался |
| NativeForms | Actual compiled MainWindow/DocumentWindow + injected controlled reader/journal/factory, native browser job/private stdio/embedded HWND: fresh repeated/changed/revoked routes, dirty child reuse, late helper exit, parent close; mutation/image deletion/history/print chooser окна | PASS, 39 checks, 0 forbidden writes, 0 remaining own windows. Unknown UI recovery-only, no repeated dispatch. Main menu не переподключён ради smoke; native seams вызваны существующим isolated proof, SQL mutation ports synthetic |
| ActualLegacy | Actual DocView.exe console on/tray restore/console off/source PrintDocs no-op | PASS; источник прежнего no-op сохранён, физическая печать не включена |
| ActualForward | Actual DocView.exe forwarding до config/splash/SQL/ready, authenticated own resident controlled queue, image121/page3 | PASS, 3 checks; byte copy в private owned TEMP для admission, не RC/package publication |
| PrintWorker | Actual STA/named pipe/job NativePrintProcess с compiled combined Report2005 adapter и controlled SOAP/SQL ports, GDI/EMF → TIFF → existing imaging worker, actual page render; bad bytes/soap/empty/worker exit/cancel/revoked admission | PASS, 15 checks, owned artifacts disposed. No physical printer, live Report2005/browser HTML/domain acceptance |

## Failures, cleanup и остатки

**First failed invocation: отсутствуют; все 14 конечных owned invocations прошли с первого запуска.** Ожидаемые отрицательные ветки (invalid startup, timeout/conversion/cancel, revoked/malformed worker results, Unknown) — assertions successful scenarios, не скрытые first failures. Parent repro и correction/regression test не понадобились. Evidence прежних failures из исходных отчётов А/Б сохраняются как исторические.

Каждый invocation имел уникальный Local mutex и собственный admission/job, конечные deadlines300s build/tests или120s GUI. Все harness receipts: Success=true, NormalExit=true, WholeTreeProven=true, RetainedSubsetProven=true, PipesDrained=true, ForcedCleanup=false; все release receipts: MutexReturned=true, SharedAdmission=false. Native form proof подтверждает exit обоих своих реальных helpers и отсутствие своих окон. Итоговый PID/starttime audit не нашёл живых собственных процессов. **STAND_RELEASED относится только к этим собственным invocations; общей блокировки нет.** Чужие процессы и файлы не очищались. Raw logs/TRX/screenshots/receipts остались в private TEMP; опубликованы безопасные scope/check/hash summaries.

Сохранённые **PRE_EXISTING**, вне merge-only scope: отсутствующие menu/CanExecute/factory bindings native mutation/copy/recovery/imageless print; MessageOnEndSign/signature consumer; native fax editor/DS_person consumer; conditional overwrite/BGA005/007/ADR0007 contract; HTML renderer. Warning CS4014 также прежний. Historical BGA018/019/020 не объявлены FIXED.

External/USER_DEFERRED gates: ordinary operator/test domain/SQL2008R2, real Report2005/news/callback origins, printer/fax/mail/UDC/scanner devices/accounts, native DPI150/200/high contrast, новая RC публикация и полный post-B20 UI/performance audit. SQL patterns/cache OFF/schema checks OFF сохранены, DDL/grants/master reinstall нет.

**Handoff:** MERGE-ONLY-07 завершён; следующий A-DESKTOP-INTEGRATION-08 / B-NATIVE-CONTRACTS-FAX-08 пакет не активирован агентом. После публикации этого отчёта работа остановлена для coordinator review; временное право integration corrections заканчивается.
