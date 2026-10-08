# Agent B — START HERE

**ACTIVE: [B-MERGE-R08](../../tasks/agent-b-pre-merge-corrections-2026-10-08.md)** в существующей codex/agent-b-b13-b14. [Review](../../audits/pre-merge-review-2026-10-08.md) просмотрел ваш handoff `7d1dddd2e0ba2ce3c5853a6e5c6d2c41c760acd1` и аудит А `39393e47112bf3939097eb03508e30407c0de1ab`.

Один пакет: исправить пустой кадр после rapid navigation; закрыть proven NotStarted/cleanup recovery seam; проверить и разобрать bounded mega PDF preparation failure. Consumer whitelist на этот пакет передан Б, А ждёт. Уже принятый product А внутри вашей истории; не объединять moving A HEAD ради fixes.

Только focused build/tests/GUI изменённых сценариев, без full suite и performance optimizations. Guard438ee53 unchanged, full-page cache OFF, preserve local/untracked. Push только HEAD:refs/heads/codex/agent-b-b13-b14, затем ждать review. Merge в integration сейчас удержан; после его выполнения проверку exact SHA получит Б.
