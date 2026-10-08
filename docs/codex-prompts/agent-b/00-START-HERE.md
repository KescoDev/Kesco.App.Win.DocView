# Agent B — START HERE

**ACTIVE: B-MERGE-R08-R2-WIRING** в codex/agent-b-b13-b14. [Актуальное дополнение задания](../../tasks/agent-b-pre-merge-corrections-2026-10-08.md), [повторный review](../../audits/pre-merge-review-2026-10-08.md) вашего `8e149a0fe2ab654db2d76d1f3857b3ba6025574b`.

M08-R1/M08-D1 приняты scoped. Остался один блокер: DemoIncomingDesktop передаётся в workflow как IAcquisitionSaveConsumer, но не передаёт новые RecoveryAuthority/ReconcileWithEvidenceAsync. Proof теряется, proven NotStarted снова становится Unknown. Подключить оба члена с учётом lazy initialization/reopen и проверить именно actual wrapper/composition. Не ослаблять generic reconciliation и не подменять proof.

Только affected recovery/composition tests, необходимый WPF build и bounded Windows proof; не повторять viewport/PDF/полный suite. Обновить существующий R08 handoff/receipt с exact tested identities. А WAIT, ownership revision17, Guard438ee53/cache OFF/schema checks OFF неизменны. Получить coordinator docs обычным FF/merge, preserve local/untracked. Push только HEAD:refs/heads/codex/agent-b-b13-b14, затем ждать review. Product merge удержан; future exact merged SHA validation остаётся Б.
