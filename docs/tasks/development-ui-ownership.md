# Текущий порядок revision40 — Native TIFF и GUI profiling

A-CONSOLE-INTEGRATION-02 принят scoped: [review](../../docs/audits/console-integration-02-review-2026-10-10/coordinator-review.md), handoff d47d9563775bd1ecc4d1447292a8837ec40fb067. Координатор не повторял Windows runtime; external gates и152 existing warnings сохранены.

- А ASSIGNED **A-NATIVE-LIBTIFF-01**, ветка **codex/agent-a-native-libtiff-2026-10-10**, [задание](../../docs/tasks/agent-a-native-libtiff-01-2026-10-10.md). Альтернативный C libtiff внутри existing worker, MSBuild DocViewTiffBackend=Managed|Native, default Managed.
- Б ASSIGNED **B-GUI-PROFILING-01**, ветка **codex/agent-b-gui-profiling-2026-10-10**, [задание](../../docs/tasks/agent-b-gui-profiling-01-2026-10-10.md). Большой actual-GUI profiling scenario, baseline сейчас, сравнение двух pinned packages от одного source после handoff А.
- [Контракт](../../docs/contracts/tiff-backend-benchmark-v1.md) и [ownership40](../../docs/tasks/tiff-profiling-ownership-2026-10-10.json) выше всех исторических ACTIVE/WAIT/ownership ниже. А владеет product/build/минимальными instrumentation changes; Б новыми profiler roots, без src/shared-file edits.
- Пользователь22:19 уточнил: **документ119 синтетический на стенде**. Использовать его реальный привязанный TIFF в GUI, не подменять1000-page metadata mock. Existing rows/files сохранить.
- Профилирование/targeted benchmark/soak теперь явно разрешены текущим поручением; прежнее scoped no-benchmark не блокирует этот пакет. Finite own-process supervisor/no shared stand lock сохраняются. No new default cache/GPU/codec changes без измерений и отдельного решения.
- --console остаётся GUI+observer; SingleInstance SID+session+product, без backend/deployment suffix. File/console политики прежние. Факсы paused, но TIFF G3/G4 codec tests допустимы. Protected host/legacy/submodules/main/tags/schemaOFF/SQL patterns/ADR0007 сохраняются.
- Ordinary commit/push только своей новой ветки. Чужие ветки/integration read-only для агентов; no force/reset/clean/rebase. Публикация заданий не запускает внешние процессы автоматически.

---

## История назначений: revision40 выше имеет приоритет

# Текущий порядок revision39 — компонентный merge выполнен

Продуктовый merge **4a4c73ca3ee0bc929a8a8fc46246e0438dde7207** опубликован в codex/docview-rewrite по последнему поручению пользователя. Это объединённая рабочая база; combined Windows build/runtime и полная интеграция консоли ещё требуют проверки.

А: **A-CONSOLE-INTEGRATION-02**, новая ветка **codex/agent-a-console-integration-2026-10-10**, [задание](agent-a-console-integration-02-2026-10-10.md). А — единственный исполнитель причинно необходимых startup/SQL/operation/shared-UI интеграционных изменений, включая узкие исправления переданных Б console/logging APIs. Б: **WAIT_A_CONSOLE_INTEGRATION_02**, без параллельных правок. Старые ACTIVE/merge hold/ownership38 назначения ниже исторические; revision39 имеет приоритет только для текущего задания.

Public **--console = обычный GUI + наблюдающая консоль**. Только private observer route работает без GUI. SingleInstance и focus/restore обязательны. Факсы остаются на паузе. Остальные product/data/protected-file границы и действующая console-output policy сохраняются. Внешние агенты не запущены этой публикацией; integration/main для агентов read-only, ordinary push только назначенной рабочей ветки.

---

# Действующее дополнение revision38 — console/logging и SingleInstance

[Точный manifest38](non-fax-completion-r2-ownership-2026-10-10.json) и [задание Б](agent-b-management-console-2026-10-10.md), [дополнение А](agent-a-single-instance-console-integration-2026-10-10.md) обязательны. R2 продолжается, merge held.

Б получает Application/Logging + Infrastructure/Logging, перечисленные logging tests, новые ManagementConsole roots и docs/logging.md. А сохраняет Program/Program.Startup/StartupCommandLine/WindowsLaunchIpc/MainWindow/business producers/existing DataAccess/csproj: SingleInstance, --console entrypoint и hooks. Один файл — один owner. Все переданные опубликованные logging blobs совпадают между текущими A/B HEAD; незапубликованную работу сохранить и сообщить, не перезаписывать.

Полные безопасные файлы Trace..Critical независимо от экранных пресетов, SQL30s только UI; explicit console Save — узкое исключение read-only HKCU. Новые требования и тесты описаны в задачах. Следующий merge не разрешён, external/domain/fax gates прежние.

---

# Действующее владение revision37 — закончить separate branches

MERGE-ONLY-09 отменён; integration write отозвано. Оба ACTIVE в своих прежних ветках. [Полный план](non-fax-completion-r2-plan-2026-10-10.md), [exact ownership37](non-fax-completion-r2-ownership-2026-10-10.json).
А — completion logic+реальный menu/selection wiring,5переданных UI files/editor-main Escape/demo-root. Б —143visual files+H02/H03 behavioral dialog fixes+переданный NativeElectronicFormPrintDesktop. Один physical file — один owner. Fax только минимальный доказанный non-fax blocker, ownerА.

Все прежние merge-only и несовместимое ownership ниже отменены/исторические.

---

# Текущий режим revision36 — MERGE-ONLY-09

А временно владеет causal merge corrections и необходимыми checks/report в codex/docview-rewrite. Б WAIT, product read-only. [Задание](agent-a-merge-only-09-validation-2026-10-10.md), [review](../audits/merge-09-2026-10-10/coordinator-review.md).

Это не передача всего backlog:7A handoff patches и2B proposals не применять; существующие H02/H03 и remainder/stamp/imageless scanner не исправлять «заодно». Факсы полностью paused. Старое parallel ownership35 ниже историческое на время merge validation; protected/legacy/main/submodules/tags остаются read-only.

---

# Действующее владение revision35 — non-fax logic / legacy UI

[План](non-fax-logic-ui-plan-2026-10-10.md), [машинный exact manifest](non-fax-logic-ui-ownership-2026-10-10.json).
А: codex/agent-a-logic-completion-2026-10-10, [вся оставшаяся доступная нефаксовая логика](agent-a-logic-completion-2026-10-10.md).
Б: codex/agent-b-legacy-ui-polish-2026-10-10, [UI/buttons/forms по legacy](agent-b-legacy-ui-polish-2026-10-10.md).
Факсы полностью paused; C08-I1 больше не следующий шаг. Один файл — один владелец;147 existing product paths Б перечислены явно, остальная non-fax logic уА. Все прежние ограничения на former B native backend для А сняты этим назначением; ограничения protected/ADR/external сохранены. Integration push обоим запрещён. Старые assignments ниже исторические.

---

# Текущий режим revision34 — MERGE-ONLY-08

А временно владеет только причинными merge corrections в codex/docview-rewrite и необходимыми validation changes; Б WAIT. Это не передача А всего функционального backlog. C08-I1 отдельно после PASS. [Задание](agent-a-merge-only-08-validation-2026-10-10.md). Прежние parallel ownership assignments ниже исторические на время проверки.

---

# Revision32 — ACTIVE, 10.10.2026

MERGE-ONLY-07 принят. Действует [исключительное владение двух независимых пакетов](parallel-completion-8h-plan-2026-10-10.md). А codex/agent-a-desktop-integration-2026-10-10; Б codex/agent-b-native-contracts-fax-2026-10-10.8часов основного scope + резерв. Program/MainWindow/DocumentWindow/signatures/shared print UI уА; native save/mutations/renderer/fax уБ. Только свои новые ветки; права integration corrections окончены. Исторические PREPARED/WAIT/revision31 ниже не действуют.

---

# Будущее владение32 подготовлено, но ещё не действует

[План восьмичасовых пакетов](parallel-completion-8h-plan-2026-10-10.md) включится только после activation новых веток. Сейчас действует revision31 ниже: А MERGE-ONLY-07, Б WAIT. Не использовать будущий whitelist для текущих product edits.

---

# Revision 31 — MERGE-ONLY-07

10.10.2026 пользователь разрешил merge и последующую проверку А. Product bd56399b5ae19471bdf5305dbc56835c324471af, tree 1330ba39e53aeb03f045665851c1f13ae5ec00ed. А в codex/docview-rewrite владеет **только причинно доказанными merge corrections** в затронутых файлах и своими checks/report. Это не передача всего backlog. Б WAIT_MERGE_ONLY_07, прежнее параллельное владение revision30 временно не активно.

Задание: [MERGE-ONLY-07](agent-a-merge-only-validation-2026-10-10.md). Product/legacy/protected запреты, finite own cleanup и USER_DEFERRED сохраняются. После PASS/review координатор выдаст новые области и ветки; shared native bindings и conditional overwrite не реализуются сейчас.

---

# Revision 30 — два активных независимых пакета

MERGE-ONLY-06 принят: [приёмка](../audits/merge-only-2026-10-09/coordinator-acceptance.md). А ACTIVE A-RUNTIME-SETTINGS-07 в codex/agent-a-runtime-settings-2026-10-09; Б ACTIVE B-NATIVE-FORMS-07 в codex/agent-b-native-save-forms-2026-10-09. **Полная таблица исключительного владения в [parallel-plan](post-merge-parallel-plan-2026-10-09.md) теперь активна.** Все прежние широкие/shared/WAIT/PLANNED назначения ниже исторические. Protected/legacy/submodule read-only; общие реестры и DIV через отдельные proposals координатору; independently buildable additive contracts, no moving refs.

Принятый product: **d67a844b023218a6bd9d3d7fd74603d61facc746**, tree **03bedd15f022cb20de4cea73b64061bd11fa49fb**. Исходный merge **5109c92cdec23a9255cfcdff52d11a9982e2ff27**, tree **aa89a12832c90609378ca56a74c052a448d6790c** принят как PASS_MERGE_ONLY, remaining_merge_defects=0. Общая база создания обеих веток/current integration до активации: **c9216346cbc3eadf10dcf9668b7d5bcf858753ff**, tree **7d536f6a89fd9115121acabd70deded137ace9d9** (добавлены отчёт и isolated proof, product после d67a844 не менялся).

# Revision 29 — текущая работа только merge-only

Пользователь 09.10.2026 19:49 МСК отменил broad A-POST-MERGE-06. **А — MERGE-ONLY-06 в codex/docview-rewrite**, Б WAIT_MERGE_ONLY. А исправляет исключительно доказанные merge regressions, с правом обычного push integration для этого scope; новые функциональные задачи и существующие gaps запрещены в integration.

[Точное задание](agent-a-merge-only-validation-2026-10-09.md). После PASS_MERGE_ONLY coordinator review и две новые ветки: [план пофайлового владения](post-merge-parallel-plan-2026-10-09.md), [будущий А](agent-a-runtime-settings-completion-2026-10-09.md), [будущий Б](agent-b-native-save-forms-completion-2026-10-09.md). До создания веток будущее владение не активно. Revision 28 ниже историческая.

# Revision 28 — единый исполнитель после merge 09.10.2026

А READY_TO_RESUME: [A-POST-MERGE-06](agent-a-post-merge-corrections-2026-10-09.md). Б STOPPED_BY_USER. Product baseline 5109c92cdec23a9255cfcdff52d11a9982e2ff27, tree aa89a12832c90609378ca56a74c052a448d6790c. [Review](../audits/merge-2026-10-09-evening/coordinator-review.md).

Весь scope этого задания принадлежит А: Program/MainWindow/DocumentWindow/StartupCommandLine, DB role composition/executors, logging/session/UI/startup splash, settings и точечные Application/Persistence/Infrastructure/UI изменения для BGA остатков. Старые границы «shared у Б» временно заменены этим назначением. А может править связанные tests/docs/migration rows B01–B20; fixed scoped evidence сохраняет границы. Новые DIV 166–199 после проверки свободного ID. Б код не меняет; новое распределение только отдельным поручением.

Protected user file, legacy/submodules и пользовательские локальные файлы read-only. Никаких новых external effects/публикаций/доменных deploy. Нет общей блокировки стенда. Обе ветки fast-forward на общий baseline; каждый агент сохраняет свой локальный checkout, без destructive sync. Координатор агентов не запускал.

# Дополнение владения — revision 27, STARTUP-SPLASH-01

[Новый обязательный splash](../features/startup-splash-requirements.md): А владеет новым WPF presenter/lifecycle interface, исходным legacy asset в новых resources, captions/DPI/layout/package; Б — shared Program/MainWindow startup readiness/error/shutdown/IPC integration. Один presenter и lifecycle owner, exact typed handoff. Existing shared startup edits остаются Б; чужие текущие локальные edits не удалять.

DB connection resolver у А, consumers у Б; logging/admission/UI у А, SQL producer/shared wiring у Б — прежние требования сохраняются. Это дополнение к заданиям, не их перезапуск; реализация требует actual GUI/package evidence.

# Дополнение владения — revision26, LOG-SQL-NOTIFY-01

[Обязательный новый контракт](../logging-sql-notification-requirements.md): А common logging config/redaction toggle/day-run sinks/retention/session SQL-diagnostic admission+30s throttle/portable contracts/WPF presenter; Б DataAccess executor SQL error classification/publication и shared Program/MainWindow wiring, устранение повторных outer error logs. DataAccess connection configuration/factories остаются А по revision25. Не создавать второй throttler/logger; обеспечить typed handoff. SQL producer не глотает оригинальное exception/outcome.

Это узкое расширение текущих заданий; существующие локальные edits сохранить. Defaults изменены прямым требованием пользователя; прежние безусловная anonymization/14days/sharedfile отменены. Нельзя сохранять старую policy как скрытый fallback. Credentials защита, остальные DB/Guard/privacy ограничения вне изменения сохраняются. Реализация ещё требует evidence.

# Уточнение владения — revision25, DB-CONNECTIONS-LEGACY-01

[Обязательное требование пользователя](../database-connection-requirements.md). А владеет отдельными legacy-key configurations и DataAccess configuration/factory, templates/preflight/deployment; Б — database-role consumers и Program/MainWindow shared composition. Нужные изменения SqlStandConfiguration.cs и новых configuration factories переданы А; существующие B workflows/provider use cases — Б. Не редактировать один parser параллельно; exact typed handoff. Остальная revision24 ниже сохраняется. Новое правило выше старого «сохранить existing env contract»; implementation compliance ещё не принята.

# Текущее владение — revision24

09.10.2026 12:21 МСК. А продолжает **A-B19-B20-DOMAIN-01**; Б audit завершён и принят scoped, теперь **B-B01-B18-REMEDIATE-01** в прежней новой B ветке. [Review](../audits/b01-b18-gap-review-2026-10-09.md), [исправления Б](agent-b-b01-b18-remediation-2026-10-09.md), [точные43existing paths/roots по пакетам](b01-b18-remediation-scope-2026-10-09.json).

| Область | А | Б |
| --- | --- | --- |
| Product | B19 settings/localization/keyboard/global preferences, B20 package/preflight/runtime config | R00–R08 B01–B18 функциональные исправления и UI, R09 причина+узкий fix |
| Existing Program/MainWindow/StartupCommandLine и R00 paths | Не начинать новые прямые edits; B19 новые partials/adapters/contract handoff; ранее сделанные edits сохранить и передать exact checkpoint | Единственный владелец новых functional integration edits B01–B18; A settings semantics сохранить |
| Other R01–R08 existing paths | Read-only для новых правок; свои уже сделанные изменения не удалять | По scopeJSON, plus narrowly required corresponding consumers/tests |
| B19/packaging/shared Controls/Guard | А в пределах прежнего задания, Guard ограничения неизменны | Read-only; не править для обхода своих failures |
| CSV/DIV | Только B19/B20 rows, новые DIV148..199 | Только affected B01–B18 rows, новые DIV200..299 |
| Audit/feature docs | Свои B19/B20/deployment roots | Свои remediation/features B01–B18, прежний audit immutable |
| Tasks/state/AGENTS/integration | Координатор | Координатор |

Не merge moving ref другого агента. Если А уже имеет изменения в зарезервированных Б existing files, сохранить их обычным локальным commit/checkpoint и дать exact files/контракты в docs/features/b19-b20/integration-handoff.md; не удалять, не stash чужие файлы, не переписывать свою работу. Координатор объединит осмысленные изменения по exact pins. Продолжать независимые пакеты без ожидания общего освобождения. Новые B19 partial файлы не должны переопределять/дублировать functional methods Б.

DEP-A19: глобальный Menu.MessageSettings/локализация/параметры остаются А. B20 final acceptance обязана учитывать21 findings Б; предварительная поставка допустима с честными gates. Current A source не был предметом B аудита. Existing protected DocumentEditingHostService.cs никому не передаётся.

Registry/DIV — единственные намеренно совместные документы с разными строками/ID ranges; не reformat всего файла. До behavior divergence запись canonical DIV обязательна, делегированное решение не равно новому одобрению пользователя; DB server-visible patterns неизменны. Tasks/state общие только координатор.

Обе ветки сохраняются: codex/agent-a-b19-b20-domain-prep-2026-10-09 и codex/agent-b-b01-b18-gap-audit-2026-10-09. Б теперь разрешены implementation/tests/обычный push в свою ветку; старый audit-only запрет отменён только в пределах этого задания.

Cache OFF, schema checks OFF, no shared stand lock, уникальный invocation/owned cleanup. USER_DEFERRED endpoints/real domain effects, ordinary operator/SQL2008R2 и native destructive gates не закрываются автоматически. Пользовательские файлы, legacy/submodules и production данные сохраняются.
