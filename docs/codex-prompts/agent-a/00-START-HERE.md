# Агент А — revision42, очередь работ

Ветка **codex/agent-a-native-libtiff-2026-10-10**. Прочитать AGENTS.md и [общий план revision42](../../tasks/image-quality-parallel-plan-2026-10-11.md).

1. Завершить [A-IMAGE-CORRECTIONS-02](../../tasks/agent-a-image-corrections-02-2026-10-11.md), выпустить immutable два correction packages и handoff Б. Не откладывать этот checkpoint ради нового функционала.
2. Затем выполнять [A-IMAGE-DETAIL-QUALITY-03](../../tasks/agent-a-image-detail-quality-03-2026-10-11.md): детали из источника при zoom, area downsampling и измеряемые улучшения worker. Окончания проверок Б ждать не нужно.
3. Соблюдать разделение файлов и immutable handoff. Старые packages/evidence не перезаписывать.

Product code/build/tests — только А. External profiler и quality-validation roots — только Б. Обычный push своей ветки; не merge/cherry-pick sibling. Факсы paused. Полноразмерный cache OFF. Задание опубликовано, внешний процесс автоматически не запущен.
