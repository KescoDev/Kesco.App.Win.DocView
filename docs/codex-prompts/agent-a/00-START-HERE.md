# Агент А — revision44, pre-merge исправления

Ветка **codex/agent-a-native-libtiff-2026-10-10**. Прочитать актуальный AGENTS.md и [review / точное задание revision44](../../tasks/image-premerge-blockers-2026-10-11.md).

Выполнить R44-1: исправить Escape/Cancel стандартного GridSplitter в preview и editor, включая второй PreviewKeyDown handler и Unloaded/close. Сохранить legacy visual commit528163cd. После focused checks выпустить новую pinned Managed/Native pair с этим UI и fix; передать menu contract Б. Не редактировать его runner.

Старые отчёты/evidence immutable. Scope предыдущих задач сохраняется; не расширять до нового рефакторинга. Обычный push своей ветки. Merge/integration/main запрещены агентам. Факсы paused. Публикация задания не запускает внешний процесс.

## Следующее поручение — только после merge

[A-POSTMERGE-CONSOLE-FILTERS-01](../../tasks/agent-a-postmerge-console-filters-2026-10-11.md) опубликовано по поручению пользователя 11.10.2026 17:05 МСК. Сначала проверка exact merge, затем комбинируемые фильтры консоли отдельными коммитами. Статус QUEUED_AFTER_MERGE; рабочую ветку и merge SHA закрепит координатор. Сейчас продолжать revision44, не менять его пакеты новой функцией.
