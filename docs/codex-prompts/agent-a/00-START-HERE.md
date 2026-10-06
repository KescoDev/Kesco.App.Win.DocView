# Agent A — START HERE

Current task: **A-DEV-03 — законченный главный workspace**.
Working/publication branch: `codex/agent-a-development`.
[Полное задание](../../tasks/agent-a-main-workspace-completion.md).
[A-DEV-02 review](../../audits/agent-a-existing-rendition-review-2026-10-06.md): принят standalone slice на tested `940fe52f`, runtime 2135/14 — отчёт исполнителя, не независимый запуск.

Один крупный этап: панели/разделители и сохранение настроек; resize/maximize; compact image controls; читаемые сообщения; готовые toolbar/status/selection/command routes и диагностика F06. Весь новый функционал/UI в этом scope делает А.
Четыре shell files Б уже перенесены координатором в эту рабочую ветку точными blobs плюс неизменяемый LegacyParityVisuals helper. [Передача](../../tasks/shell-metadata-transfer-2026-10-06.json), [ownership](../../tasks/development-ui-ownership.md).
**42 views Б по revision3 [whitelist](../../tasks/ui-parity-initial-whitelist.json) не менять**, особенно metadata. Helper заморожен. Код остальных B views/screenshots не импортировать.

Сначала вся логика/UI этапа, внутри точечные проверки; один итоговый suite и связный GUI набор. Не повторять A-DEV-02 или successful runtime после docs-only commits. Отдельных full cycles на S01–S05 не требуется.
Native/B14/browser/DB gates остаются закрыты. Общий стенд последовательно с Б.
Сохранить локальную работу, получить обновления своей ветки, реализовать весь этап, опубликовать `docs/audits/agent-a-main-workspace-handoff.md` и обычный push. Затем ждать review. Не менять coordinator state/review.
