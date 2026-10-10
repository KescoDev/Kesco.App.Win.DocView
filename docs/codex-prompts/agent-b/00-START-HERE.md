# Агент B — revision34

**WAIT_MERGE_ONLY_08.** Пакет и исправление приняты scoped и объединены. Прежнюю задачу не продолжать; product не менять до следующего задания.
Product merge **b35ed189fd7991d36eb6283d4ec27cf24937a6b3**, tree **69eea89de73665b3d4cbab7b4b806f5146832060**.
[Приёмка](../../audits/merge-08-2026-10-10/coordinator-review.md). Сохранить local/untracked/protected, без reset/clean/force. C08-I1 не делать в merge-проверке. Процессы автоматически не запускались.

---

## История — не исполнять прежние ACTIVE

# Агент B — revision33, точечное исправление после review08

**ACTIVE B-COPY-08-R1**, та же ветка **codex/agent-b-native-contracts-fax-2026-10-10**.
[Текущее задание](../../tasks/agent-b-copy-capture-r1-2026-10-10.md) · [проверка координатора](../../audits/parallel-08-review-2026-10-10/coordinator-review.md).
Сохранить local/untracked/protected работу, получить coordinator docs обычным fetch/безопасным fast-forward; не reset/clean/force. Большой пакет08 повторно не запускать.
Исправить capture до SQL-await и дать causal controlled regression; shared UI А не менять.
После точного corrective report остановиться для coordinator review. Integration/main не менять; live endpoints/domain/publication не запускать.

---

## История — прежние задачи не возобновлять

# Агент Б — START HERE, revision32

**ACTIVE B-NATIVE-CONTRACTS-FAX-08**. Рабочая ветка **codex/agent-b-native-contracts-fax-2026-10-10**.
[Полное задание](../../tasks/agent-b-native-contracts-fax-8h-2026-10-10.md), [владение32](../../tasks/parallel-completion-8h-plan-2026-10-10.md), [приёмка merge](../../audits/merge-only-2026-10-10/coordinator-acceptance.md).

Принятый product **bd56399b5ae19471bdf5305dbc56835c324471af**, tree **1330ba39e53aeb03f045665851c1f13ae5ec00ed**. Общая исходная база новых веток **b076a98120c8fceefc8ef4b8b77185e30634d799**, tree **86b10b9a0acfb4028aaff5880d397a0b9fb5715c** (отчёт и отдельная обёртка проверки, product не менялся).

1. Сохранить local/untracked/experiments/protected файлы; перейти на новую ветку обычным fetch/безопасным switch. Не reset/clean/force/rebase. При локальном конфликте — отдельный worktree, без потери прежней работы.
2. Выполнить весь основной пакет примерно8часов и доступный резерв2–3ч; external gate не останавливает независимые пункты. Не ждать другой ветки.
3. Писать product/tests/report только в свою новую ветку. Shared source другого владельца read-only; exact signatures/lifetime/injection handoff, moving refs не импортировать.
4. Финал report.md/json в docs/audits/agent-b-native-contracts-fax-2026-10-10/, exact product SHA/tree/binary pins, actual/controlled/external scope, first failures, own cleanup, gates. Общие CSV/DIV/state/AGENTS — coordinator proposals, не прямые edits.

MERGE-ONLY-07 больше не выполнять, прежние пакеты не возобновлять. В integration новые исправления не писать. Задание опубликовано в GitHub; процессы агента автоматически не запускались.

---

## История — не исполнять

## Следующий пакет подготовлен, пока НЕ начинать

[B-NATIVE-CONTRACTS-FAX-08 — примерно8часов + резерв](../../tasks/agent-b-native-contracts-fax-8h-2026-10-10.md), [будущее владение/порядок](../../tasks/parallel-completion-8h-plan-2026-10-10.md). Сейчас **WAIT_MERGE_ONLY_07**. Новая функциональная ветка появится после PASS/review; подготовка не активирует работу в старой ветке.

# Агент Б — START HERE, revision 31

**WAIT_MERGE_ONLY_07. Прежний самостоятельный пакет завершён handoff и объединён.**
Твой итоговый **504e35363f75c12ce795ec46d19db3c4b3dba624** включён в product merge **bd56399b5ae19471bdf5305dbc56835c324471af**, tree **1330ba39e53aeb03f045665851c1f13ae5ec00ed**. [Source review](../../audits/merge-2026-10-10/coordinator-review.md).

А проверяет этот exact commit в codex/docview-rewrite по [MERGE-ONLY-07](../../tasks/agent-a-merge-only-validation-2026-10-10.md). Сейчас не продолжать native-save-forms, не исправлять shared composition и не начинать overwrite/ADR work. Сохранить local/untracked/experiments, protected files и evidence. Это ожидание назначения, не блокировка стенда.

После принятого PASS координатор создаст новые ветки: А — общая интеграция, Б — отдельный исходный/серверный контракт перезаписи. Сейчас будущие пакеты не активны; старые refs остаются. Никаких reset/clean/force/rebase или push product в integration/main.

---

## Исторические назначения — не исполнять

# Агент B — START HERE, revision 30

**ACTIVE**: [полное задание](../../tasks/agent-b-native-save-forms-completion-2026-10-09.md). Рабочая ветка **codex/agent-b-native-save-forms-2026-10-09**. Старые задания закрыты/отозваны и не возобновляются.

Принятый product: **d67a844b023218a6bd9d3d7fd74603d61facc746**, tree **03bedd15f022cb20de4cea73b64061bd11fa49fb**. Исходный merge **5109c92cdec23a9255cfcdff52d11a9982e2ff27**, tree **aa89a12832c90609378ca56a74c052a448d6790c** принят как PASS_MERGE_ONLY, remaining_merge_defects=0. Общая база создания обеих веток/current integration до активации: **c9216346cbc3eadf10dcf9668b7d5bcf858753ff**, tree **7d536f6a89fd9115121acabd70deded137ace9d9** (добавлены отчёт и isolated proof, product после d67a844 не менялся).

1. Проверить свежие AGENTS.md, coordination-state.json и [пофайловое владение](../../tasks/post-merge-parallel-plan-2026-10-09.md). Сохранить local/untracked/protected файлы; при конфликте отдельный worktree. Никаких reset/clean/force/rebase.
2. Перейти на новую собственную ветку, сверить общий base и activation marker. Не продолжать в старой ветке или integration.
3. Выполнить весь пакет Б0–Б8, обычные commits/push только своей ветки. Не ждать другую ветку и не запрашивать подтверждение после каждого подпункта; при внешнем gate продолжать доступную независимую часть.
4. Отчёт report.md/json — в docs/audits/agent-b-native-save-forms-2026-10-09/. Exact SHA/tree, binaries, findings→checks, first failures и owned cleanup обязательны. Common registry/DIV изменения только в собственные proposals, exact typed handoff координатору.

MERGE-ONLY-06 повторно не выполнять; прежние проверки не выдавать за acceptance изменённого кода. SQL/schema/cache/USER_DEFERRED/independent invocation ограничения сохранены. Агенты получают задания через GitHub; автоматический запуск процессов не выполнялся.

---

## Исторические назначения (не исполнять)

## WAIT_MERGE_ONLY — 09.10.2026 19:49 МСК

Б пока не работает. А проверяет только merge regressions в codex/docview-rewrite. Широкое единоличное задание А отменено. После PASS_MERGE_ONLY и review координатор создаст для тебя **новую** ветку и большой [B-NATIVE-FORMS-07](../../tasks/agent-b-native-save-forms-completion-2026-10-09.md) по [плану разделения](../../tasks/post-merge-parallel-plan-2026-10-09.md). Сейчас PLANNED, не начинать и не править старую ветку. Локальную работу/evidence сохранить.

## STOPPED_BY_USER — после вечернего merge 09.10.2026

**Работу не возобновлять.** Твой stopped checkpoint 5d115962ac465dcf778cb209b0969ec5a839ffdd включён в product merge 5109c92cdec23a9255cfcdff52d11a9982e2ff27; история и stop-report сохранены. [MERGE-VAL-06](../../audits/merge-2026-10-09-evening/coordinator-review.md). Ветка синхронизирована с общим baseline; это не новое поручение на реализацию.

Исправления и оставшийся BGA backlog переданы А в [A-POST-MERGE-06](../../tasks/agent-a-post-merge-corrections-2026-10-09.md), ownership revision 28. Не конкурировать за shared files и не продолжать прежнее задание ниже. Локальные/untracked/experiments и свои evidence сохранить; чужие процессы/файлы не очищать. Ждать отдельного задания пользователя/координатора.

## Новое указание пользователя — STARTUP-SPLASH-01

[Заставка запуска](../../features/startup-splash-requirements.md): сразу показать legacy картинку Архива cabinet.Image, скрыть после готовности главного окна. А — presenter/resources/package, Б — shared startup/IPC wiring. Показ до длительной инициализации, закрытие по событию готовности/error/cancel, не по фиксированному таймеру. SQL-уведомления доступны пользователю. Включить в текущую работу и подтвердить в следующем handoff.

## Новое указание пользователя — DB-CONNECTIONS-SOURCE-02

Для каждой строки подключения: **HKCU\SOFTWARE\Kesco → при отсутствии значения одноимённая переменная окружения**. Имена legacy DS_user/DS_doc/DS_person/DS_buh. [Точные требования и проверки](../../database-connection-requirements.md). А реализует общий resolver/preflight; Б применяет результат, без собственного fallback. Изменение включить в текущую работу и подтвердить в следующем handoff; предыдущие logging/ownership требования сохраняются.

## Новое обязательное указание — LOG-SQL-NOTIFY-01

Прочитать [требование пользователя](../../logging-sql-notification-requirements.md) и дополнение своего задания: default отключение анонимизации включено; logs максимум3дня с date/run separation; default SQL notifications включены, пользователь может закрыть; одинаковая ошибка show/log максимум1раз за30секунд в текущем запуске. А — общий logging/session admission/UI, Б — SQL error producer/shared wiring. Защита authentication secrets сохраняется, прежний blanket redaction отменён. В следующем handoff подтвердить выполнение/remaining. Текущую работу сохранить и продолжить.

## Новое обязательное указание — DB-CONNECTIONS-LEGACY-01

Прочитать [требование пользователя о строках подключения](../../database-connection-requirements.md) и применить в текущем задании: каждая БД отдельная строка, имена точно DS_user/DS_doc/DS_person/DS_buh, без общего подключения/fallback. А — конфигурация/factories/template/preflight, Б — consumers/composition; взаимодействие по typed handoff, без копирования moving ref. В следующем отчёте явно подтвердить ознакомление и остатки. Текущую локальную работу сохранить.

# Agent B — START HERE

**ACTIVE B-B01-B18-REMEDIATE-01**. Аудит `e3bfce70ab8c48a91ce42d3784cf5acfb919ba3d` принят scoped. Ветка прежняя: codex/agent-b-b01-b18-gap-audit-2026-10-09. Теперь разрешены product fixes/tests по [полному заданию](../../tasks/agent-b-b01-b18-remediation-2026-10-09.md), [ownership24](../../tasks/development-ui-ownership.md), [scopeJSON](../../tasks/b01-b18-remediation-scope-2026-10-09.json).

Получить coordinator update без reset/clean/force; работать в собственном checkout, сохранив local/untracked/user files. Начать R04a paged Save, затем R01 IPC, R03 fax/scan и остальные независимые пакеты; R00 wiring с каждым готовым контрактом. Все21findings в closure register,3historical instability требуют root cause. Не ограничиваться новым планом или первым slice.

А продолжает B19/B20; его moving ref не импортировать. Сохранить B19 contracts, protected DocumentEditingHostService.cs/Guard/DB patterns и пользовательские gates. Новые DIV200..299; CSV только affected B01–B18. Никаких общих locks/полногоsuite/реальных внешних отправок. Итог docs/audits/b01-b18-remediation-2026-10-09/report.md и closure.json, ordinary push только своей ветки; затем exact SHA и review.
