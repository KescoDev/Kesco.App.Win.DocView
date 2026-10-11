# Агент Б — revision42, очередь работ

Ветка **codex/agent-b-gui-profiling-2026-10-10**. Прочитать AGENTS.md и [общий план revision42](../../tasks/image-quality-parallel-plan-2026-10-11.md).

1. Завершить [B-GUI-PROFILING-CORRECTIONS-02](../../tasks/agent-b-gui-profiling-corrections-02-2026-10-11.md) на frozen correction packages А. Уже опубликованные исправления и interim pilot сохранить; не переделывать закрытое.
2. Параллельно готовить независимый toolkit/oracles по [B-IMAGE-QUALITY-VALIDATION-03](../../tasks/agent-b-image-quality-validation-03-2026-10-11.md); final acceptance выполнить на exact новых packages А отдельной серией.
3. Соблюдать разделение файлов и immutable handoff. Старые packages/evidence не перезаписывать.

Product code/build/tests — только А. External profiler и quality-validation roots — только Б. Обычный push своей ветки; не merge/cherry-pick sibling. Факсы paused. Полноразмерный cache OFF. Задание опубликовано, внешний процесс автоматически не запущен.
