# Агент А — revision45, исправления перед merge

Ветка **codex/agent-a-native-libtiff-2026-10-10**. Прочитать актуальный AGENTS.md и [review / задания revision45](../../tasks/image-output-premerge-corrections-2026-10-11.md).

Выполнить A-OUTPUT-CORRECTIONS-45: точно локализовать Unsupported при TIFF→PDF119/37314/37315/122, исправить product с сохранением данных/границ памяти, передать factual output contract123/121 и новую immutable Managed/Native pair. SourceAcquire сам по себе не доказывает дефект held-source copy. Profiler Б не редактировать.

R44 scoped PASS сохранены, Full и overall acceptance пока CHANGES_REQUIRED. Обычный push своей ветки; integration/main/merge запрещены агентам. Факсы paused. Публикация не запускает внешний процесс.

## После merge

[A-POSTMERGE-CONSOLE-FILTERS-01](../../tasks/agent-a-postmerge-console-filters-2026-10-11.md) остаётся QUEUED_AFTER_MERGE. Координатор назначит отдельную ветку от exact merge SHA: сначала проверка объединённой базы, затем фильтры отдельными коммитами.
