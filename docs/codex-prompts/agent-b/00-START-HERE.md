# Agent B — START HERE

Current task: **B-UI-01, revision 2 / SHELL priority**.
Working/publication branch: `codex/agent-b-legacy-ui`.

Сначала прочитать [уточнение пользователя: главное окно](../../tasks/agent-b-main-window-legacy-ui.md), затем [основное задание B-UI-01](../../tasks/agent-b-legacy-ui-parity.md), [ownership](../../tasks/development-ui-ownership.md) и [объединённый whitelist 40 файлов](../../tasks/ui-parity-initial-whitelist.json).

Сохранить и опубликовать уже выполненную работу по Catalog/Folders/Search и промежуточный handoff. Это не завершение всей UI-задачи и не приёмка. Затем приоритетно довести готовую композицию главного окна, меню и кнопок до legacy в переданных четырёх файлах. Сравнивать реальные legacy/before/after, а не только зелёные GUI-тесты. Существенные необоснованные отличия не допускают закрытия; blocked части перечислять отдельно.

Новые функции/окна, ViewModels, handlers и bindings остаются у А. Остальные MainWindow files, editor/save/content, общие resources/CommandIcons — вне разрешения Б. DIV-052 и защитное поведение сохранять.
Browser research/B14 не продолжать. Существующую локальную работу не стирать; получить обновления своей ветки обычным workflow, затем commit/push только в неё. После handoff координатор проверяет результат, назначает исправления либо следующий batch.
