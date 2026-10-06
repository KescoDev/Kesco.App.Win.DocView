# Agent B — START HERE

Current task: **B-UI-01 revision 2 / SHELL — corrections required**.
Working/publication branch: `codex/agent-b-legacy-ui`.
Последний [shell review](../../audits/agent-b-shell-checkpoint-review-2026-10-06.md): checkpoint `5d633ad579fece53e6e413256bb3849db3444e5d` **NOT_ACCEPTED**.
Выполнять [конкретные исправления/evidence](../../tasks/agent-b-shell-checkpoint-corrections.md), затем оставшуюся разрешённую работу текущего [SHELL](../../tasks/agent-b-main-window-legacy-ui.md). Прежние [dialog corrections](../../tasks/agent-b-ui-01-checkpoint-corrections.md) сохраняются.

BUI-R01 новая IsEnabled binding ещё не устранена; нужны доступные реальные synthetic картинки и focused clean-commit provenance. Результаты 17/17 и 6/6 GUI не закрывают visual parity или failing resize/splitter scenarios. Legacy SOURCE_REFERENCE_ONLY остаётся ограничением.

[Whitelist 40 файлов](../../tasks/ui-parity-initial-whitelist.json) и [ownership](../../tasks/development-ui-ownership.md) неизменны. S01–S05 записаны как открытые owner requests; это не разрешение функциональных правок Б или одновременного редактирования А. Сохранить dialog и shell commits, уточнить текущие publication SHA в handoff. Следующий batch не выдан, новые формы А не переданы.

А выполняет A-DEV-02 в DocumentSave; весь новый функционал/UI остаётся у него. Б не возвращается к browser/B14 и не меняет Content/MessagePane/общие resources/commands/bindings. GUI одного стенда выполнять последовательно. Получить обновления своей ветки с сохранением локальной работы, обычная публикация только в свою ветку; затем review.

**Уточнение пользователя 06.10, 20:49 МСК:** скриншоты Б нужны для review, но не включаются в итоговое дерево `codex/docview-rewrite`/`main` при будущем merge. Сохранять их отдельно от продуктовых assets, перечислить exact evidence paths и исходный SHA; не удалять единственную копию до приёмки. Координатор исключит снимки и контейнеры с ними до публикации интеграционного коммита. [Полное правило](../../tasks/development-ui-ownership.md). Запрет не снимает обязательную визуальную проверку.
