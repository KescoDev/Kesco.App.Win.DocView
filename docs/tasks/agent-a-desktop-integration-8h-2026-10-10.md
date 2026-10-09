# A-DESKTOP-INTEGRATION-08 — сквозная интеграция готовых функций, ориентир 8 часов

**ACTIVE — A-DESKTOP-INTEGRATION-08.** Работа только в новой ветке **codex/agent-a-desktop-integration-2026-10-10**. MERGE-ONLY-07 принят; к нему не возвращаться. Принятый product **bd56399b5ae19471bdf5305dbc56835c324471af**, tree **1330ba39e53aeb03f045665851c1f13ae5ec00ed**. Общая исходная база новых веток **b076a98120c8fceefc8ef4b8b77185e30634d799**, tree **86b10b9a0acfb4028aaff5880d397a0b9fb5715c** (отчёт и отдельная обёртка проверки, product не менялся).

Полное функциональное задание активировано координатором. Ordinary commit/push только своей новой ветки, integration ведёт координатор. Перед началом сохранить local/untracked/protected файлы; можно использовать свой текущий рабочий каталог после безопасного переключения, отдельный worktree нужен лишь при конфликте локальной работы. Восьмичасовой ориентир и резерв сохранены полностью.


Обязателен [план и исключительное владение](parallel-completion-8h-plan-2026-10-10.md). Исходные основания: merge bd56399, оба report.md/json от09.10, runtime-settings-completion/integration-handoff.md и native-save-forms-completion/integration-handoff.md. Функциональные изменения **теперь разрешены после activation**, в отличие от MERGE-ONLY-07.

## Результат пакета

Готовые native операции должны быть доступны через настоящий desktop маршрут: меню/toolbar/клавиатура -> актуальная capability -> captured source -> owned window -> observed result/refresh/cleanup. Не ограничиться регистрацией factory и тестом её прямого вызова. Электронная форма печатается независимо от изображения через подтверждённый report renderer; неподдерживаемый HTML остаётся явно недоступным. Настройка MessageOnEndSign имеет доказанный source contract и подключённого потребителя. Real devices/domain/publication не включать.

## Очередь — 8 часов основного объёма

| Блок | Ориентир | Законченный результат |
| --- | --- | --- |
| А0 | 0:30 | Именная карта незавершённых команд и готовых baseline ports |
| А1 | 1:30 | Native copy/delete/eform-delete/document-merge и отказ/refresh через actual desktop |
| А2 | 1:45 | Imageless electronic form print и UDC identity composition |
| А3 | 1:00 | Видимый exact-operation recovery без повторной записи |
| А4 | 1:00 | MessageOnEndSign: единая source-backed семантика и реальный signature consumer |
| А5 | 0:45 | Клавиатура, captions, доступность и диагностика подключённых маршрутов |
| А6 | 1:30 | Сквозные адресные проверки, исправления и полный handoff |
| **Итого** | **8:00** | Основной объём; дальше резерв при быстром закрытии/локальном gate |

### А0 — точная карта entry points

Создать docs/features/desktop-integration-8h/command-matrix.md: legacy action/context, existing main/context menu/shortcut, CanExecute, concrete handler/factory, captured identities, success/Unknown/refusal/refresh. Указать Work/Found/Catalog/Shared/DocumentNode и child только где действие реально предусмотрено legacy. Missing binding отдельно от backend gate. Рядом SourceLine->NewSymbol->ActualProbe. Старые отчёты не переписывать.

### А1 — законченные native команды

Использовать уже слитые ShowCopyAsync, OpenNativeImageDeleteAsync, OpenNativeArchiveMutationAsync и B-owned factories. Добавить меню/клавиатуру/CanExecute в общих файлах А. NativeSave service не дублировать, B-owned internals не переписывать.
- Copy as new rendition — явное копирование, выбор destination/точных source graph/pages; не подменять Replace.
- Delete image, delete document, delete electronic form: актуальные source/capabilities и существующие предупреждения, including second whole-document confirmation. Не вводить новый SQL/preflight side effect.
- Merge: ровно две фактически выбранные записи, исходный first/survivor/removed порядок, описание и текущие права. Не получать вторую identity из изменившегося selection после await.
- Пока действие pending, повторное/конфликтующее действие недоступно. После committed/Unknown сообщить правильный outcome; сохранить текущую selection/context, refresh через существующую очередь без бесконечного повторного read. Dirty owner не теряет draft.
- Replace/previous printed/remainder оставить объяснимо недоступными по ADR; никаких enabled no-op. Ошибка capability не должна выглядеть как «успешно».
- Check: реальная invocation меню/shortcut, current/stale/revoked, смена selection после captured click, отмена подтверждения, один dispatch, success vs Unknown, parent close. Control ports, без реального удаления архивных данных.

### А2 — печать формы без изображения

В Program создать DS_doc SqlElectronicFormPrintReader, существующие artifact/process/catalog/delivery owners, IsolatedElectronicFormPrintRenderer и NativeElectronicFormPrintDesktop из accepted baseline. FeatureEntryPoints.NativeElectronicFormPrint и общий Menu.Print должны поддерживать ElectronicData без SelectedImage и без Email.
- ReportingServiceURL/origins брать только из source-backed существующего configuration контракта; не угадывать URL, auth, registry/env имя. Missing/invalid/unsupported показывать явно. Нельзя делать сетевой probe из CanExecute/UI getter; асинхронный captured capability state и final recheck.
- printWindowFactory -> actual preparation.Selection, request.Form=null, actual printer, исходные paper/margins и Original scale. Preparation borrowed до Closed дочернего окна; render ровно один раз; double Dispose/use-after-close/early dispose исключить.
- PrintFeatureFactory/DeliveryCoordinator и adapter resources имеют одного владельца. При error/cancel/construction failure освобождать только own resources.
- UDC overload получает реальный DocumentId/FormId; не создавать фальшивый DocumentImageMetadata. Physical submission по существующему disabled gate, no actual spool/UDC driver test.
- Изображение продолжает печататься старым путём. Form-only Report2005 поддерживается при валидном configured capability; HTML print template до отдельного решения недоступен.
- Проверка actual menu -> real chooser -> prepared actual controlled worker rendition -> owned print view/cancel, плюс image regression. No fake renderer claims: controlled SOAP/worker bytes отдельно от live report server.

### А3 — recovery из интерфейса

Сделать минимальный source-consistent entry в A-owned MainWindow (новый partial MainWindow.NativeRecovery.cs допустим) либо diagnostic operation action для точного GUID, пользуясь OpenNativeImageDeleteRecoveryAsync/OpenNativeArchiveMutationRecoveryAsync и прежним Save recovery.
- Не добавлять новую очередь/journal/backend; если enumeration текущего journal не поддержано, явный exact operation ID input вместо сканирования произвольных файлов.
- Запись относится к сохранённому actor/targets, а не current main selection. Missing/deleted doc допускается как historical evidence, без новых полномочий.
- Confirm/Delete/Merge не показывать как повтор допустимого действия; Unknown не лечится resend. Отказ, Confirmed, open fence, wrong actor, invalid ID, повреждённая запись видимы и различимы.
- После открытия/закрытия main продолжает работать, нет лишнего refresh текущего чужого документа. State держится в existing owner.
- Проверка actual recovery entry, correct/wrong actor, current selection unrelated, known/Unknown, reopening, shutdown.

### А4 — MessageOnEndSign без двух конкурирующих значений

Сначала сверить legacy SettingsDALC/выбор подписанта и все current consumers. В коде одновременно есть Documents IMessagePreferenceStore/MessageSettingsViewModel.Current и отдельный JsonSignaturePreferencesStore/SignaturePreferencesService с тем же смысловым именем. **Не объявлять их независимыми только по комментариям и не выбирать источник произвольно.**
- Составить source table: где читается/пишется настройка, default, chooser temporary choice, scope current/substitute employee, момент сохранения относительно signature.
- При однозначном legacy контракте соединить confirmed preference с actual chooser/intent/post-commit через existing service, сохранив explicit chooser choice и captured workspace/employee-for distinction. Не делать silent write/migration registry/БД, не добавлять server fields.
- Если semantic ambiguity требует решения, подготовить узкий decision proposal с 2–3 вариантами и влиянием; этот пункт DECISION_REQUIRED, сразу перейти к А5/резерву.
- Только после consumer binding показать editable настройку в message settings. Cancel не меняет persisted setting, Unknown reread без retry; никакой автоматической отправки сообщения. Committed signature не повторяется из-за failed optional follow-up.
- Локальные layout/preferences и server setting не смешивать. Лишний store не удалять без source-compatible миграционного решения.
- Check chooser off/on/explicit change/cancel, sign success+followup failure, role/substitution change, captured document after selection switch, one message composer без implicit send.

### А5 — довести подключённый интерфейс

Только touched routes: RU/EN/ET captions/error reasons, tab/focus/Esc/Enter и default-No опасных confirmations, menu/shortcut availability и status after cancellation. Использовать existing localization, не переводить документный текст/SQL. Флаги/settings действуют на следующие операции с immutable captures.
Проверить SQL ошибка от нового consumer проходит через общий publisher/logger/UI и не логируется повторно outer catch; business error не теряется при diagnostic failure. Предупреждение CS4014 в deferred message notice исправить здесь, если ownership/наблюдение задачи подтверждены; одного '_ =' без анализа lifetime недостаточно.

### А6 — свести сквозной результат

Выполнить один финальный affected build и минимальные focused regressions всех изменённых контрактов; actual main/menu/child checks на exact product. По новым операциям admission/refusal/cancel/confirmed/Unknown/recovery/close — только применимые ветви. Непроверенный domain/device не маскировать.
Обновить command-matrix фактом CONNECTED или именованным остатком. В docs/audits/agent-a-desktop-integration-2026-10-10/report.md/json: product SHA/tree, commands->source->evidence, build warnings, first failures, no accidental writes, retained/closed owners, gates, резерв/остаток. Общие CSV/DIV/state не менять; proposals в docs/proposals/agent-a-desktop-integration/. Handoff Б/координатору в docs/handoffs/agent-a-desktop-integration/.

## Резерв при раннем завершении/блокере (ещё 2–3 часа полезного объёма)

1. Проверить сохранённые main/child native-save follow-up factories: PersonMessage/PersonalMailingListsFirst и committed optional form результат в actual combined route; исправлять только A-owned wiring.
2. Замкнуть недоступность команд на busy/substitute/revoked/закрывающемся owner во всех реально используемых contexts из command-matrix. Добавить недостающую короткую причину, не новый бизнес-gate.
3. Проверить жизненный цикл notification/recovery/print-window при tray restore, смене языка и application close. Лишь новый конкретный дефект требует повторного smoke.
4. Source-only runbook/preflight: Document.exe не вводить, apphost DocView.exe; arbitrary cwd/current user, missing DS optional, valid configured report origin. Sealed ZIP не менять и не публиковать.
5. Вне своего ownership составить exact interface request, не садиться ждать и не править B-owned source.

## Что не считается завершением

Factory exists, но меню недоступно; тест напрямую вызвал новый метод, но реальный command не подключён; unavailable renderer назван реализованным; recovery повторяет action; hidden warning вместо потерянного outcome; два setting sources с неясным приоритетом. Если внешнее ограничение реально — показать готовый независимый код и точную недостающую зависимость, продолжив весь остальной пакет.

## Режим работы и сохранённые ограничения

Это ориентир на **8 часов полезной автономной работы**, не гарантированная длительность и не требование выждать таймер. Оценки блоков ориентировочные. Не останавливаться после первого исправления, первого внешнего gate, пары зелёных тестов или промежуточного коммита: пройти весь основной список, затем доступный резерв по приоритету. Если весь основной и резервный объём действительно исчерпан раньше, дать поимённое доказательство, а не искусственно растягивать тестирование. Если к восьми часам работа осталась — закончить безопасный текущий этап, опубликовать checkpoint с точным остатком; unfinished не называть COMPLETE.

Обычные commits/push только в своей **новой активированной** ветке; meaningful checkpoint после законченной функциональной части, не запрос разрешения на каждый шаг. Self-review diff перед commit. Shared source другого владельца не редактировать и moving refs не импортировать. Работать на общем accepted baseline с backward-compatible additive contracts; потребности другой стороны передавать через точные signatures/lifetime/ownership примеры в своём handoff и продолжать независимые пункты. Статусы CONNECTED/IMPLEMENTED_NOT_WIRED/EXTERNAL_GATE/DECISION_REQUIRED разделять.

Приоритеты неизменны: .NET10/WPF C# без XAML, MVVM/portable Core, SQL2008R2 и исходные server-visible patterns. Cache OFF/schema/column checks OFF. Отдельные DS_user/DS_doc/DS_person/DS_buh, HKCU SOFTWARE/Kesco first, fallback same-key env только при отсутствии; REG_EXPAND_SZ и explicit TLS values сохраняются. DS_buh недоступен — не повторять соединение. Логи readable default, secrets исключены, date/run <=3дня, SQL UI+log 30s admission. Не менять legacy, submodules, tags/main/integration, protected DocumentEditingHostService.cs; сохранить local/untracked/experiments, без reset/clean/force/rebase.

Нет общей stand/RDP блокировки: уникальная invocation, конечный supervisor, own PID/starttime/session/descendants/fixtures и фактический exit/drain. Чужие процессы/файлы не очищать. Не публиковать raw secrets/данные/скриншоты автоматически. Нет DDL/grants/master reinstall/новых серверных опций/драйверов. Domain/ordinary operator/SQL2008R2, реальные browser/report/device/EWS/fax/scanner endpoints и новая RC публикация остаются USER_DEFERRED. Не запускать physical send/print ради отчёта. Реализацию доступной части закончить на controlled ports, отдельно указать пределы. Неподдержанное поведение не выдумывать и ADR/бизнес-правила самовольно не ослаблять.

Сначала source-backed логика, затем её legacy UI и адресные проверки. Не делать full suite, повторные принятые большие матрицы/benchmark или новый тест на каждую механическую правку. Обязательны проверки реального изменённого маршрута, а не только нового класса в изоляции. Первый failure сохранять; product, harness и environment причины разделять. Отчёт указывает точный product SHA/tree, actual binaries и границы evidence; documentation-only commit не выдаётся за проверенную новую сборку.
