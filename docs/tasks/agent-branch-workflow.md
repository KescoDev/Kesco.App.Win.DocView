# Публикация агентов — revision24

Текущие ветки: А `codex/agent-a-b19-b20-domain-prep-2026-10-09`; Б `codex/agent-b-b01-b18-gap-audit-2026-10-09`. Оба имеют право commits и обычного push своей работы/финального handoff без промежуточного разрешения. Б теперь implementation R00–R09, прежний audit-only запрет отменён в scope [задания](agent-b-b01-b18-remediation-2026-10-09.md).

Получать coordinator updates своей origin branch обычным fast-forward/merge, сохраняя local/untracked/user files. Не reset/clean/force чужих изменений. Б может использовать собственный текущий checkout; отдельный worktree создавать, если это нужно для сохранения локальной работы. Не импортировать moving A/B ref; shared integration объединяет координатор по exact pins. Старые шесть agent branches удалены, их не восстанавливать.

А push только HEAD:refs/heads/codex/agent-a-b19-b20-domain-prep-2026-10-09; Б только HEAD:refs/heads/codex/agent-b-b01-b18-gap-audit-2026-10-09. Не main/integration/submodules/tags/--all/--mirror/force. После checkpoints продолжать работу, после финального полного handoff передать task/source/report SHA и ждать review. Во время исполнения не опрашивать remote без причины; прежний опрос после финала15мин сохраняется.

Tasks/state/AGENTS/ownership — координатор. Product/docs boundaries revision24; registry rows/DIV ranges разделены. Визуальные/функциональные live gates не закрывать только сборкой или constructor proof.
