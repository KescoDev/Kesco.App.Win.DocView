# A53 — внешняя отмена SQL, исправления А

Статус: **SOURCE_FIXES_IMPLEMENTED_TESTED_SCOPED; COORDINATOR_REVIEW_REQUIRED**. Проектный end-to-end SQL120 не объявляется PASS.

Product: `163514b5b4c9db5a98e64b1cae64be842ade959f`, tree `31e1bd177ba3bb9cb9c1752c1ff7672e9ee444a7`. Ветка `codex/agent-a-forms-ui-2026-10-12`. Задание/review: coordinator `1abd77c58e406b3a74f1b7f1ae2bda313a4df8d4`. Handoff/patch/inventory: Б `3ceb83a4e7cade3ac4cbe7a2f72c3c21279c5cf1`.

Предварительный отдельный commit `8cc56ac306a651f671dc46c7cb63d5bab045de55` импортирует только неизменённый DatabaseAwareDeadline.cs из `92ceb0e311b147275598c29fa488d653f7b4f869`, blob `966cc3136a6c3f035500450e807e2a56a926107d`. API/реализация Б не менялись. Остальной product Б, включая исполнитель SQL120, **не импортировался**. SQL120 остаётся единственным default на command boundary Б; А не устанавливает120 в сервисах/формах и не меняет SQL/connection strings.

## Поведение

ElectronicFormNavigationService больше не создаёт CTS10 перед ReadFormAsync/чтением URL; EmployeeProfileNavigation не создаёт CTS30 перед чтением UsersURL. Reader получает исходный caller token. То же исправление для SQL-only подготовки NativeElectronicFormPrintDesktop, callbacks выбора похожих документов, настроек Message/Workflow/OperatorLanguage и текущих фактов archive review/электронной печати. Закрытие/отмена продолжают передаваться собственными linked lifetime tokens.

Существующие конечные бюджеты смешанных операций зарегистрированы через frozen DatabaseAwareDeadline: фактический executor Б приостанавливает их на SQL admission/open/execute/cleanup, затем возобновляет остаток. Во время SQL пользовательские и lifetime tokens не приостанавливаются. Сроки для bounded validation/очереди/подтверждения/файлов/декодера/доставки сохраняют прежние значения. Результаты записи, восстановление и запрет автоматического повторного dispatch не изменены.

Критичные editor seams AccessService10, PropertyService30, SessionFactory preparation2min зарегистрированы. SessionFactory по-прежнему ограничивает копирование/инспекцию и освобождает непереданную lease; session/thumbnail код Б не менялся. PropertyService использует свой уже существующий TimeProvider и для non-SQL бюджета, что позволяет проверять реальный service детерминированно.

DocumentSaveCoordinator захватывает неактивный бюджет **при успешном admission**, вместе с контекстом вызывающего владельца; consumer активирует тот же scope и освобождает его на всех исходах, включая истёкшую очередь. Бюджет создаётся до публикации в channel; при отказе TryWrite освобождается сразу. Duplicate/rejected requests не создают новый таймер. Это необходимо, потому что consumer Task.Run создан до появления бюджета окна. Одна замена таймера внутри consumer не защитила бы caller budget.

## Классификация patch и дополнительных seams

[hunk-classification.json](hunk-classification.json) содержит все86 исходных hunks из60 физических файлов: old declaration, exact original hunk, действие и причину. Исходные номера относятся к pinned patch, не к новым строкам.

| Действие | Hunks |
|---|---:|
| Registered non-SQL phase budget | 75 |
| Queue admission/consumer handoff вместо предложенной однострочной замены | 1 |
| Не изменён: только picker/confirmation/owned release, без SQL | 4 |
| USER_DEFERRED_FAX | 4 |
| REVIEW_REQUIRED_SHARED_FAX_SHUTDOWN | 2 |

Четыре non-SQL исключения: DocumentSaveViewModel.PickAsync, DocumentMergeSelectionViewModel подтверждение, DeliveryCoordinator.ReleaseRetainedAsync, DocumentSaveCoordinator.ReleaseOwnedAsync. Общие stand15min command/5min shutdown из DocumentSaveStandViewModel оставлены на review смешанного fax/shutdown owner; эта ветка не разрешает отложенный fax scope.

| Дополнительный маршрут | Решение |
|---|---|
| ElectronicFormNavigation / EmployeeProfileNavigation | Удалены10/30 auto deadlines; исходный caller token и central SQL policy |
| NativeElectronicFormPrintDesktop.CreateAsync | SQL-only facts: удалён30s auto deadline |
| MainWindow.LegacyCallbacks оба similar reads | Удалён30s auto deadline; linkage cancellation сохранён |
| Preferences Message/Workflow private Deadline; OperatorLanguage read/save | Собственный lifetime CTS остаётся, redundant30s timer удалён |
| SearchEmployeeInput | Последовательный bounded SQL catalog поиск, non-SQL30s budget зарегистрирован; LDAP deadlines не менялись |
| Notifications.ReconcileAsync | SQL context и receiver reconciliation: registered30s, отдельный lifetime token |
| DocumentSavePreparation.TransferNativeSourcesForShutdown | SQL/journal verification + files: registered2min, linked caller retained |
| MainWindow.Features | Registered1min construction scope активируется внутри owned async task; scope не оставляется ambient на UI caller. Fax/ExternalFax сохраняют прежний plain1min timer |
| MainWindow.ElectronicForms initial-route waiter | Удалён90s timer: initial route выполняется в отдельном child context. Caller/close CTS сохранён; child SQL/browser deadlines принадлежат самому child |
| DocumentArchiveReview current facts | Удалён10s timer; caller retained |
| DocumentArchiveReview confirmation/recovery | Registered3min/30s mixed budgets и owner lifetime |
| DocumentStampMaintenance | Registered5min serialization/authority/write budget; без изменения write groups/retry |
| MailConversationSession | Registered20/60s mixed source authorization/EWS budget; EWS/attachment provider deadlines не менялись |
| ElectronicFormPrintPreparation | SQL-only ReadFactsAsync без20s timer; Create/Prepare/Render registered3min/45s/30s. Принтер/renderer имеют прежние отдельные сроки; dispose45s сохранён |
| WorkflowWindow/browser host | HTTP/native load70s, host startup40s, cold browser65s и print-worker75s сохранены |
| Core electronic-form stop | ClearAsync10s — только browser shutdown, сохранён |

## Проверки

**260/260 PASS**, skipped0, final supervised invocation `DocView-A53-tests-final-ba75a207b4214d878a16e8f8f7435d72`, `SqlBudgets53` в tools/validation/forms-ui-50/Invoke-Proof.ps1. Это selected filter, не полный suite; backend Managed.

Семь новых cases проверяют реальные A callers: Form metadata + fallback две SQL-фазы35s (70s суммарно), Employee URL35s, nested/sequential PropertyService reads с30s local/10s owner budget, возврат non-SQL таймера после SQL, caller cancellation обоих URL routes, finite non-SQL PropertyService adapter и queued recovery с captured submitting owner. Управляемый reader явно вызывает SuspendForDatabase, имитируя executor boundary. Чистые navigation readers дополнительно проверяют равенство token исходному caller: скрытый короткий linked timer отсутствует. Queue test создаёт consumer **до** owner scope и не dispatch-ит запись. Эти тесты не являются реальным SQL35s receipt.

Existing selected regressions покрывают property writes/cancellation, archive copy event waits, settings close, editing opening/revocation, delivery/save duplicate/dispatch/cleanup, native form print, archive review, stamp administration, subscriptions, messages/work/folder rules. Полный список фактически исполненных test names/counters фиксирован в report.json; отсутствие класса в filter не считается coverage.

Первый прогон:102 PASS/2 FAIL из104, обе ошибки — negative origin tests без их explicit test opt-in. Product navigation policy не менялась. Повторный и финальный прогоны260/260 с `DOCVIEW_BROWSER_ENFORCE_ORIGINS=true` **только в дочернем test launcher**. В продуктовой среде allow-list по умолчанию выключен, URI форм берутся из БД; настройка окружения/поставки не менялась. Прямое уточнение пользователя сохранено.

Targeted Release build: Forms50.Proof (включает WPF DocView) + Browser.Host, sequential `-m:1 --disable-build-servers -p:UseSharedCompilation=false`, exit0. Финальная сборка exact product закреплена в report.json. Публикация пакета/GUI/реальный SQL в A53 не запускались.

Каждый запуск использовал уникальный Local mutex и конечный owned-process supervisor. Все деревья завершились, pipes drained, forced cleanup=false; finally явно освободил свой mutex. Raw stdout/TRX/process identities остаются в private TEMP; в Git только безопасный агрегат. Protected host проверен только git index metadata: `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. Frozen cursor blobs прежние; untracked protected host и tools/validation/merge-only-09 сохранены.

## Оставшиеся gates и точный handoff

[inventory-review.json](inventory-review.json) сохраняет все329 **консервативных** исходных строк с original declaration/line/disposition и A53 решением. Это не329 дефектов. Все104 A_HANDOFF_REQUIRED из pinned inventory покрыты исправлением/классификацией своего scope либо явным fax/shared-stand исключением. Неизвестные mixed boundaries не объявлены non-SQL/PASS по одному имени файла.

Вне60-file/A52 seam whitelist остаются exact owner-review candidates:48 boundary/ownership rows,41 editor/output/worker rows,18 SQL receipt/observation rows и2 shared-fax shutdown hunks. Их полный поимённый handoff в inventory-review.json. Особенно **не объявлять120 end-to-end** для plain receipt CTS в SqlSharedFolderStore.Memberships/Grants, SqlFolderRuleStore.OriginalCrud, SqlCatalogStore.OriginalResolve, SqlDocumentSignatureStore, NativeArchiveMutationBoundary/NativeImageDeletionBoundary, пока владелец не подтвердит фазовый seam. StoragePicker/Message selection/Print/Udc/OwnedFeature и другие mixed outer scopes вне переданного whitelist также имеют exact REVIEW_REQUIRED, без предположения о разрешённых конкурентных edits.

Необходимы coordinator review этих scope/owner boundaries и совместимое объединение с Б: центральный executor + B-owned Catalog/session/artifact budget changes + R53-02 editor retry fix. После merge — real SQL through A callers и один narrow48-page combined runtime с фазовым trace; старые180/210s DEADLINE_FAILED не переписываются как PASS. Б35s SQL receipt не используется как A acceptance. Native runtime не проверен этим Managed unit/build прогоном.

Старые статусы сохранены: original dispatcher cause UNKNOWN_CAUSE; foreground ENVIRONMENT_BLOCKED; real domain/TIFF REAL_NOT_VERIFIED. Факсы USER_DEFERRED_FAX и close122 paused. R53-02 принадлежит Б. Integration/main не изменялись, moving product refs не merge-ились. После ordinary push — остановка до review.
