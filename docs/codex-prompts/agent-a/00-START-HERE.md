# Agent A — START HERE
ACTIVE: [A-B15-B18-01](../../tasks/agent-a-b15-b18.md). Новая ветка `codex/agent-a-b15-b18`.
Последнее поручение пользователя 07.10.2026 20:01 МСК отменяет WAITING_FOR_B и прежний запрет выдачи пакетов. [Переход, контракты и ownership](../../tasks/parallel-b13-b18-2026-10-07.md).
Один пакет B15–B18, без остановок после подэтапов. Б выполняет scoped MERGE-VAL-03 и B13–B14, затем локально объединяет готовые результаты в своей ветке.
А не меняет B13/B14/shared composition/Guard; новые feature files и integration-request по заданию. Общий изменяемый стенд последовательно, при проверке merge приоритет Б.
Сохранить старую local/untracked работу, не reset/clean/force. Push только HEAD:refs/heads/codex/agent-a-b15-b18. Handoff docs/audits/agent-a-b15-b18-handoff.md + .json. Реальные внешние интеграции отдельно от simulator.
