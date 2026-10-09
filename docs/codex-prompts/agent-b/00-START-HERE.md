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
