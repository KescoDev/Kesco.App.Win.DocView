# Проверка A62 координатором — 20.10.2026

Reviewed HEAD: `46e2c9080fb2fcc0a2c9f7c97449a48f0dde6b80`.
Статус: **CHANGES_REQUESTED**, продолжение А в той же codex/docview-rewrite.
[Задание А63](../../tasks/agent-a-memory-source-review-fixes-63-2026-10-20.md).

Проверены исходники, diff от задания A62, изменённые тесты и отчёт агента. Координатор самостоятельно Windows build/GUI/SMB прогоны не выполнял; runtime числа ниже — evidence агента.

## Вывод

Снимок реализован как полная копия сжатых исходных bytes в anonymous pagefile-backed shared section. Reader полностью копирует источник, закрывает его и завершается до публикации. Parent удерживает handle, decoder подключает read-only view на запрос. Это объясняет отсутствие скачка private memory DocView; не является гарантией физической резидентности всех bytes.

В A62 TIFF583949642 Б: parent private peak54,0→53,8 МиБ, workers72,5→74,1; отдельно source budget556,9 МиБ. Для этого применены env1024/1536 МиБ, а defaults256/512 отказывают такому файлу. Пользовательский установленный бинарник/лог не идентифицирован; нельзя утверждать, что его запуск использовал новый маршрут. Агент сообщил, что поставку не публиковал.

## Замечания

- **R63-01, blocking:** исчез прежний compatible read при DB size/page mismatch и реальное автоматическое уведомление этого маршрута. SourceSnapshot отвергает длину, ProcessPageRenderer обрабатывает коррекцию только snapshot==null. ArchivePageCountMismatch60Tests заменены на отказ; notification tests теперь напрямую вызывают helper. Требуется восстановить пользовательский просмотр с фактическими параметрами, не ослабляя write preflight/подтверждённую invalidation.
- **R63-02:** reported actual-window PDF child-random-page31,5→124,9мс, причина не доказана. Требуется воспроизведение, разложение времени и исправление с пятью сопоставимыми прогонами на final code. Нет оснований считать остальные standalone ускорения закрытием этой регрессии.
- **R63-03:** начальные лимиты не адаптированы к реально имеющемуся большому корпусу, хотя A62 разрешал обоснованную корректировку. Проверка только с env overrides недостаточна для ordinary launch. Требуется пригодный стандартный профиль с общим бюджетом и управляемыми отказами.
- **R63-04:** сделать путь загрузки, actual bytes и final release проверяемыми по обычной диагностике. Не трактовать budget как physical RAM; не менять архитектуру ради показания одного process counter.

## Что сохраняем

Shared snapshot lifetime, изоляцию codec worker, read-only IPC, отсутствие новых прикладных временных исходников, финальную правку initial-refresh race, cacheOFFdefault, Native primary. Protected blob по Git metadata остаётся `abf9a00dd0f61be53ee2f8530d805368d6b83e76`.
A62 сообщает142Native+142Managed focused PASS и дополнительные GUI/parity проверки; это полезное evidence, но оно не отменяет потерю прежнего mismatch-контракта.
Старые A61 gaps и live acceptance остаются OPEN. Нового merge нет: результаты уже находятся в rewrite. Изменения этой публикации — только документация и назначение работ.
