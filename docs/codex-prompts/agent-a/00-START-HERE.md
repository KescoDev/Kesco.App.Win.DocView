# Agent A — START HERE

Current task: **A-DEV-01-C1 — исправление удержания recovery handle**.
[Пошаговое задание](../../tasks/agent-a-subset-recovery-retention-corrections.md).
[Review A-DEV-01: CHANGES_REQUESTED](../../audits/agent-a-main-development-review-2026-10-06.md).
Working/publication branch: `codex/agent-a-development`.
Reviewed handoff: `a1a5f0043b03c7a8836e9694fd032cbd9f1af435`; executor-tested code: `f8024d7c4d2103b0f27f919dfbc5ec46816a23dd`.

ADEV-R1: Unknown/partial SavePart P → другое сохранение Q заменяет LastSaveResult → UI recovery больше не достигает P. Исправить доступность/владение и доказать interleaved regression local/UNC. Следующий функциональный этап пока не назначен. Ожидаемый отчёт: `docs/audits/agent-a-subset-recovery-retention-handoff.md`.

[Ownership](../../tasks/development-ui-ownership.md), [40 Б reserved files](../../tasks/ui-parity-initial-whitelist.json).
Основная разработка и весь новый UI — А. Б продолжает визуальный batch с приоритетом главного окна; его файлы не менять. Кандидаты новых B13 форм ещё не переданы.

Основное [A-DEV-01](../../tasks/agent-a-main-development.md) сохраняется как исходный контракт; текущая correction-задача имеет приоритет по очередности. BUI-F06 остаётся OPEN/not reproduced; catalog-worker startup/read flakiness не объявлять исправленной. Полный предыдущий run 2095/2095 и GUI 14/14 — отчёт исполнителя, не приёмка дефектного пути.

Получить обновления своей ветки с сохранением локальной работы. Выполнить исправления/tests/GUI, опубликовать handoff обычным push в свою ветку, затем ждать review. Не merge чужую ветку, не открывать production B14/browser/native gates, не менять coordinator review/state самостоятельно. Общий desktop/SQL стенд использовать последовательно с Б и явно освободить в отчёте.
