# Agent A — START HERE

## Проверка координатора 07.10.2026 — доставить завершённый результат

Пользователь сообщил, что А закончил работу. На момент проверки GitHub ветка А всё ещё указывала на `71cfa0870a0786461049a4d860b958309cf904f2` (назначение MERGE-VAL-02); в каталоге merge-validation есть только candidate-* материалы MERGE-PRE-02. Это не заключение о локальном выполнении: post-merge результат пока не опубликован и не проверен.

**Следующее действие А — опубликовать уже полученные результаты MERGE-VAL-02** в предусмотренные заданием `agent-a-handoff.md` и `agent-a-receipt.json` через clean reporting worktree в текущую ветку `codex/agent-a-development`, обычным push. Сначала получить текущий origin и сохранить все свои изменения. Указать exact tested SHA/tree, полный suite/skips, обязательные SQL/GUI gates, cleanup и итог SUCCESS/FAILED/BLOCKED. Если результат уже опубликован в другом месте, дать точный ref/SHA/path и доставить его в назначенную ветку без повторения проверок.

**Не повторять успешные тесты или GUI ради публикации документов.** Если завершён только MERGE-PRE-02, прямо указать это и продолжить непроведённые обязательные проверки MERGE-VAL-02 по исходному заданию. Не подменять post-merge отчёт candidate-результатами. Новых продуктовых задач нет; Б ждёт. Ротация веток только после принятого post-merge SUCCESS.

**Сейчас MERGE-VAL-02: обязательная проверка уже опубликованного объединения.**

Merge в `codex/docview-rewrite`: **`00a1dec5a33d4965c636c0ff0abdc625ad71341b`**.
[Точное задание и команды](../../tasks/post-merge-validation-2026-10-07.md).
Проверять этот SHA в clean detached worktree: Windows Release build, полный unfiltered current suite с documented SQL/save stand opt-ins, обязательные применимые GUI gates. MERGE-PRE-02 принят; не повторять его вместо этого отдельного post-merge прогона.

Handoff `docs/audits/merge-validation-2026-10-07/agent-a-handoff.md`, receipt `agent-a-receipt.json`; ordinary push только в существующую `codex/agent-a-development`. Product corrections отдельно согласует/переносит координатор. Все local/untracked work сохранять; reset/clean/force/новые рабочие ветки запрещены.
Б ждёт, стенд не занимает. Новые независимые этапы/ветки только после SUCCESS этого задания и coordinator review. [Review кандидата](../../audits/merge-validation-2026-10-07/candidate-coordinator-review.md).
