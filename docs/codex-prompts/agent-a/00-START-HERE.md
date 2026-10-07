# Agent A — START HERE

A-DEV-06 evidence checkpoint `1acd232d2c5ded91a351d108cb96aa3bf11ac7e4` записан: connected synthetic search GUI reported PASS на неизменном product `58ff295`, но **A06-R1/R2 не реализованы** — после задания нет product/test diff.

Сейчас выполнить только единый [correction A06-R1/R2](../../tasks/agent-a-search-workflow-review-followup.md) по [checkpoint review](../../audits/agent-a-search-evidence-checkpoint-review-2026-10-07.md): owner state при faulted close и наблюдение DocumentWork shutdown outcome. Добавить focused adapter regressions и scoped build. Не повторять portable1965, connected search GUI или host/focus diagnosis. Ownership revision8/exact30 Б неизменны; нового функционального этапа/READY_FOR_VISUAL/production integration нет. Ordinary push только своей ветки, затем review.


## Поручение пользователя 07.10.2026 11:06 МСК

**До merge нового большого этапа нет.** Завершить текущие A06-R1/R2 и подтверждённые исправления A-DEV-06, опубликовать handoff; после приёмки ждать объединения. Затем координатор объединит результаты; А проверит опубликованную integration-версию с прогоном тестов, Б ждёт. Только после успешной проверки и review координатор создаст новые ветки и выдаст команды перехода с независимыми заданиями. Сохранить local/untracked work и текущую ветку. [Общий порядок](../../tasks/merge-and-branch-rotation-2026-10-07.md).

## Уточнение 07.10.2026 11:17 МСК

После merge получить отдельную команду MERGE-VAL-02 на проверку exact SHA codex/docview-rewrite и прогон тестов. Проверять объединённую версию в чистом detached worktree, не прежний A source. До принятого успешного результата этой проверки новые рабочие ветки А/Б и новые этапы не создаются. [Полный порядок](../../tasks/merge-and-branch-rotation-2026-10-07.md).
