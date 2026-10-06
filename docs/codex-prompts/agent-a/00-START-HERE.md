# Agent A — START HERE

Current task: **A-DEV-02 — existing rendition / printed replacement desktop**.
Working/publication branch: `codex/agent-a-development`.
[Пошаговое задание](../../tasks/agent-a-existing-rendition-desktop.md).
[Review C1](../../audits/agent-a-recovery-retention-review-2026-10-06.md): ADEV-R1 закрыт в standalone scope; A-DEV-01 с correction принят по исходникам и reported runtime evidence. Tested `fc220bdbdcbfc083301ad6953dd1cabcd94959cc`, handoff `53ef80a1cb0c5c41227b03dce91d128136d7e2c7`.

Довести сохранение rendition в существующий документ и замену печатной формы через реальный stand UI, existing engine/admission/recovery, tests и local/UNC GUI. Ориентир 6–8 часов. Принятый C1 hold распространяется на новые команды; native SQL/B14/browser gates закрыты.

[Ownership](../../tasks/development-ui-ownership.md), [40 reserved files Б](../../tasks/ui-parity-initial-whitelist.json) неизменны. MainWindow/Content/MessagePane owner requests Б не включены в этот этап. Особенно S04/S05 нельзя исправлять в frozen files без отдельной передачи. BUI-F06 и catalog startup flakiness OPEN. Новые формы остаются кандидатами до review и точной передачи координатором.

Сохранить локальную работу, получить обновления своей ветки обычным workflow, выполнить задание и опубликовать `docs/audits/agent-a-existing-rendition-desktop-handoff.md`. Затем ждать review. Не импортировать Б и не менять coordinator state самостоятельно. Общий desktop/SQL fixture — последовательно, по актуальной занятости, с явным освобождением.

**Уточнение пользователя 06.10, 20:47 МСК:** выполнять связные крупные этапы; внутри этапа — точечные проверки, один итоговый full suite и необходимый GUI после всей логики/UI. Не повторять успешные runtime-прогоны после docs-only изменений и не дублировать в GUI комбинаторику contract tests. [Постоянное правило](../../tasks/development-ui-ownership.md), раздел «Крупные этапы и соразмерные проверки»; текущий A-DEV-02 уже уточнён. Это не новое функциональное назначение и не повод начинать проверку заново.
