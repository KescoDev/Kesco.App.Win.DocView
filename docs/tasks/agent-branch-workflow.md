# Публикация работы агентов — 09.10.2026, revision23

| Агент | Единственная текущая рабочая remote branch |
| --- | --- |
| А | `codex/agent-a-b19-b20-domain-prep-2026-10-09` |
| Б | `codex/agent-b-b01-b18-gap-audit-2026-10-09` |

Разрешены локальные commits и обычный push своей работы/финального handoff без повторного разрешения. Сохранить local/untracked/user files; получить новую ветку через fetch и отдельный worktree. Старые refs не удалять/не переписывать. При non-fast-forward прочитать свою origin branch, сохранить обе истории ordinary merge; force/reset чужой работы запрещены.

```powershell
# Только А:
git push origin HEAD:refs/heads/codex/agent-a-b19-b20-domain-prep-2026-10-09
# Только Б:
git push origin HEAD:refs/heads/codex/agent-b-b01-b18-gap-audit-2026-10-09
```

Не push main/integration/чужие ветки/submodules/tags и не применять --all/--mirror/--force. Не импортировать чужой moving branch; coordinator объединяет после review. Промежуточный commit не завершает задачу. После полного handoff проверить published remote SHA, сообщить task/report paths и results/gates; затем ждать нового задания по своему START-HERE. Во время выполнения GitHub не опрашивать без причины; после handoff сохраняется прежний15-minute polling workflow агента. Это не создание новой автоматизации координатора.

AGENTS/tasks/ownership/state ведёт координатор. Б пишет только свой audit/helper root; А — scope B19/B20 из задания. Последнее пользовательское назначение и ownership revision23 выше старых branch lists в исторических файлах.
