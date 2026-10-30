# А66 ACTIVE — начать сейчас; GUI А65 отложено пользователем

**Актуальный приоритет после review 30.10.2026:** проверен `101df210`; [review](docs/audits/agent-a-visual-parity-66-2026-10-25/coordinator-review-2026-10-30.md), commit `5c92d1db`. Новых блокирующих дефектов просмотренного product-кода не найдено. F01: зачтены новые loaded resize/history и manual100/splitter receipts, добрать только остаток на актуальной геометрии. F02: popup классифицирован как штатный ToolTip, повторное исправление не требуется. [Обновлённый остаток задания](docs/tasks/agent-a-visual-parity-66-2026-10-25.md), commit `b08eeb53`: закончить визуальные отличия и исходную матрицу трёх пилотов, physical100/150/keyboard и interactive chrome; исправить устаревшие текущие статусы F03 и сдать единый completion-report. Старые blockers в нижних исторических указаниях не возобновлять, если уже есть scoped proof. A66 ACTIVE; А продолжает без ожидания нового разрешения после каждого commit; Б WAIT; GUI А65 DEFERRED_BY_USER. Полная приёмка не объявлена. Прежняя ветка, постоянные ограничения и последнее явное назначение моделей сохраняются; merge/новая ветка/публикация не назначены.

**Новое поручение пользователя 29.10.2026 — исправить и закончить A66.** Проверена сдача `b622deb4`; [review новых изменений](docs/audits/agent-a-visual-parity-66-2026-10-25/coordinator-review-2026-10-29-gui-followup.md), commit `47648249`. [Обязательное задание на завершение](docs/tasks/agent-a-visual-parity-66-2026-10-25.md), commit `88a9ee1f`: сначала R66-F01 — защита высоты viewport при промежуточной ширине, splitter и Empty/SourceUnavailable; затем F02 — классификация popup после rename Enter/Escape и исправление причины; F03 — доступные evidence и согласованные статусы. Далее закончить исходную матрицу трёх пилотов, ordinary Main/default renderer и legacy comparisons100/150%. Не повторять принятые C01–C03 целиком. Сразу подтвердить получение/решение в диалоге и acknowledgement, затем работать без ожидания нового разрешения. По внешнему блокеру — конкретная причина/минимальное действие и продолжение независимых работ, без циклов одинаковых попыток. A66 ACTIVE в `codex/docview-rewrite`; Б WAIT; GUI A65 DEFERRED_BY_USER. Финальная сдача по критериям задания, не очередной отчёт только о подготовке. Все постоянные границы и текущие назначения моделей сохраняются; обычный push разрешён, поставку не публиковать.

**Сразу подтвердить получение назначения:** по прямому указанию пользователя 26.10.2026 агент А должен до длительной работы отписаться в своём рабочем диалоге и commit/push короткого `docs/audits/agent-a-visual-parity-66-2026-10-25/acknowledgement.md`. Сообщить время/прочитанный commit/ветку, принятое решение (GUI А65 отложено, начинаю А66), конкретный первый шаг и имеющиеся блокеры либо безопасную точку перехода из текущей операции. Не ждать итогового отчёта или повторного разрешения; после подтверждения продолжить работу. Подробности — в актуальном задании А66, дополнение `13a1c3fb`.

**Прямое поручение пользователя 26.10.2026: отложить GUI-подтверждение А65 и приступить к А66.** А работает в `codex/docview-rewrite`, Б WAIT; новую ветку не создавать. [Актуальное задание А66](docs/tasks/agent-a-visual-parity-66-2026-10-25.md), activation commit `b1b20536fd4a5e54e522958f5ece299cffb3e252`.

Это назначение имеет приоритет над всеми нижними историческими ACTIVE А65, QUEUED/приостановлен А66 и требованием сначала закончить GUI А65 в review `7231cd97`. Текущий product checkpoint А65 до `15b6d078` проверен без новых блокирующих замечаний.

- **Сейчас приступить к А66:** инвентаризация/установка недостающего dev tooling → эталоны legacy и карта форм → общие компоненты → пилоты Поиск, Сохранение в архив, общая Email/Disk. Точные критерии геометрии, снимков, поведения и сдачи — в задании. Цель — воспроизведение legacy, не новый дизайн.
- **GUI А65 — DEFERRED_BY_USER:** обычное Main reopen 37326/447 и 37327/448, затем Menu.Exit0. Сохранить IDs/receipts/pins, не считать PASS, не повторять Completed записи. Не возвращаться автоматически; ждать отдельного назначения. Прежние ограничения TIFF и исторический PDF-инцидент остаются явно открытыми, но не блокируют А66.
- Недоступный desktop не повод ждать GUI А65: выполнять независимую подготовку tooling и source-анализ legacy. Визуальную приёмку самого А66 без фактических эталонов/снимков не объявлять выполненной; блокеры фиксировать адресно.
- Сохранить локальную работу; без reset/clean/force. Обычный push разрешён, публикация поставки не разрешена. Protected host, Native/cacheOFF/RAM lifetime/SQL0+120, SingleInstance/focus/tray, paused факсы и последнее явное назначение моделей сохраняются.
- Правила существующего таймера ниже действуют; дубликатов не создавать. Получив назначение, агент приступает без дополнительного подтверждения. Публикация текста сама по себе не запускает внешний процесс.

---

# А65 ACTIVE — довести настоящий native save, PDF, replacement и local editor

Актуальное решение пользователя 25.10.2026 после review отчёта `0709fab0544d5fb525ad33e0f20fcd2668095b6b`. **А работает в codex/docview-rewrite, Б WAIT, новая ветка не нужна.** [Обновлённое задание А65, R65-01…05](docs/tasks/agent-a-document-save-65-2026-10-25.md), commit задания `b23c590358da4c28ebce8fc22d757d51154fc6b9`.

1. **Серверный стенд подготовлен.** Разрешены настоящие native GUI→SQL/master/COM→file→reopen на собственных помеченных fixture выделенного тестового стенда, включая штатный effectful discovery. Старое отсутствие разрешения на fixture/discovery больше не блокер. Подтвердить фактический target и не трогать production/чужие документы.
2. **OLE Automation включить при необходимости штатному save:** пользователь разрешил это на тестовом SQL-инстансе. Зафиксировать before/after и runtime результат. Другие обнаруженные неисправности/нужные изменения сервера — конкретная причина и минимальное решение на утверждение; xp_cmdshell без доказанной необходимости не включать. Не подменять native components заглушками.
3. **Полный PDF-сценарий и исходный инцидент:** реальная запись и обычное повторное открытие; недостающие сведения запросить конкретно и своевременно. PASS другого файла не доказывает исправление исходного инцидента.
4. **Replacement включить, реализовать и протестировать:** утверждён вариант B — legacy-compatible non-atomic через существующий серверный контракт, для обычного image, существующей печатной формы и SavePart remainder. Обновить ADR0007/decision47/capability. Не ждать повторного выбора A/B/C; не выдавать legacy за atomic CAS. Свежие проверки, один dispatch, partial/unknown/reconciliation, без слепого retry.
5. **Завершить ShowLocalEditorAsync(existingDocument != null)** и native dirty-editor routes; проверить ownership/identity/cancel/focus и фактические bytes/reopen.
6. Дополнительно: invalidation старых RAM просмотров/миниатюр после замены, согласованность main/Ctrl+W, сохранность последующих dirty правок, частичные сбои/recovery и точные receipts по каждой ветви. Simulator PASS не закрывает native acceptance.

Это поручение заменяет прежние запреты А65 на native tests/replacement, но не разрешает production writes, произвольные DDL/права/серверные изменения, публикацию или доступ к protected host. Native/cacheOFF/SQL0+120/RAM lifetime/paused факсы и последнее явное назначение моделей сохранить. А66 следующий, после завершения А65 и review; если уже начат, сохранить работу и вернуться к А65 в безопасной точке. Правила существующего таймера ниже сохраняются; новый таймер не создавать. Публикация задания не означает запуск внешнего процесса.

---

# А66 QUEUED после А65 — точная визуальная копия legacy

25.10.2026. Пользователь поручил организовать задания, критерии приёмки и установку недостающего инструментария. [А66: визуальные эталоны, инструменты и три пилота](docs/tasks/agent-a-visual-parity-66-2026-10-25.md).

**Не прерывать А65.** По актуальному поручению пользователя сначала закончить native-сохранение и replacement согласно R65-01…05, затем review координатора; сдача только simulator scope не открывает переход к А66. А66 остаётся следующим этапом в той же codex/docview-rewrite. Б WAIT. Сначала инвентаризация/установка недостающих FlaUI, Node LTS + локальные pixelmatch/pngjs, использование VS runtime inspection и при необходимости Snoop/Accessibility Insights. Установка dev tooling на выделенном стенде разрешена поручением; версии закреплять, официальные источники проверять, в поставку ничего не добавлять.

Далее: реальные legacy эталоны и извлечение Designer/resx/runtime параметров → общие компоненты Legacy → пилоты поиска, сохранения в архив и Email/Disk → программные overlay/pixel/geometry отчёты + проверка поведения. Визуальная приёмка по измерениям/снимкам; functional PASS не заменяет parity. Не подменять baseline новой реализацией, physical DPI — LayoutTransform, реальные формы — mock. После пилотов coordinator review перед массовой доводкой.

Все постоянные границы, последнее назначение моделей, protected/Native/cacheOFF/SQL0+120/факсы paused и запрет публикации сохраняются. Обычный push разрешён. Публикация задания сама по себе не запускает внешний процесс и не создаёт нового таймера.

---

# Таймер координатора — правила работы, 25.10.2026

Прямое указание пользователя: таймер служит не только уведомлением, но и поручением выполнять новые задания **после завершения текущей работы**.

- Во время активной работы таймер можно и следует отключать, чтобы не накапливать одинаковые события. На стенде OTR-AGENT-W-DEV используется Windows Scheduled Task `DocView-CoordinatorCheck-10min` (интервал 10 минут); управление — `Disable-ScheduledTask` / `Enable-ScheduledTask` с этим именем. Не создавать дубликаты таймера или новые диалоги для каждого тика.
- Найденное новое назначение ставить в очередь с его commit/ссылкой. Сначала закончить текущую работу, затем переходить к следующему актуальному заданию без дополнительного подтверждения. Тик таймера не прерывает текущую задачу, не меняет её scope и не запускает параллельно отдельное назначение. Уже выполняемое задание повторно не запускать.
- Перед переходом в простой **самостоятельно проверить** `git status`, выполнить `git fetch origin`, прочитать актуальные remote `AGENTS.md`, изменения `docs/tasks` и связанные review/report через `git show`/`git diff`. Сохранять local work; без reset/clean/force. Обновление рабочей ветки выполнять безопасно по действующим правилам задания.
- Если после завершения текущей работы в очереди есть готовое активное назначение, сразу приступить к нему, оставив таймер отключённым на время исполнения. Если нового задания нет — включить таймер на время простоя. Не выдавать незавершённую работу за завершённую ради перехода к следующей; внешние блокеры и сданный независимый scope фиксировать согласно требованиям самой задачи.
- Полученный с задержкой тик во время работы не требует повторного включения таймера. Явные STOP/WAIT/pause/отмена пользователя имеют приоритет; отменённый таймер самостоятельно не восстанавливать. Временное отключение на время работы отличать от отмены пользователем.
- Таймер не расширяет полномочия: protected host, Native/cacheOFF/SQL0+120/RAM lifetime, paused факсы и запреты production writes/реальной отправки/печати/сканирования/публикации сохраняются. Использовать последнее явное назначение моделей пользователя.

---

# А65 ACTIVE — сохранение документов в архив

25.10.2026. Пользователь поручил после проверки агента перейти к сохранению документов, если по текущему этапу нет дальнейших блокирующих исправлений. Координатор проверил `dc2d26767bab68b664445607c67120a7916b7648`: узкая C03 product-правка принята по статическому review, новых блокирующих замечаний не найдено; Windows-прогоны координатор не повторял. **А ACTIVE A65 в codex/docview-rewrite; Б WAIT.** [Новое задание](docs/tasks/agent-a-document-save-65-2026-10-25.md).

А64 не объявляется полностью принятым: Escape drag, physical DPI/wide, работающий legacy GUI, авторизованный EWS entry и невоспроизведённый TIFF edge остаются открытыми и не блокируют независимый этап сохранения. Старые указания ACTIVE А64 ниже — история; не возобновлять бесконечные проверки вместо А65.

Приоритет А65: форма как legacy, новый документ из PDF/TIFF/внешней папки/Сканера, новое изображение существующего документа, dirty editor capture и подтверждённый save→reopen. Пользователь 25.10.2026 разрешил native replacement: реализовать вариант B (legacy-compatible non-atomic) для всех трёх ветвей и обновить ADR0007/decision47 согласно R65-03; без подмены замены копией или ложной CAS-гарантии. Protected/Native/cacheOFF/SQL0+120/RAM lifetime/факсы paused сохраняются. Обычные commits/push разрешены, новую ветку не создавать, поставку не публиковать. Публикация инструкции не запускает внешний процесс агента.

---

# А64 — обязательные исправления по review checkpoint

22.10.2026. Пользователь добавил в [текущее задание А64](docs/tasks/agent-a-unified-send-export-64-2026-10-21.md) **R64-C01: сохранность HTML при редактировании письма** и **R64-C02: группировка документов по identity вместо названия**.
Оба пункта обязательны для полной приёмки, вместе с оставшимися Archive/Pdf/Large/UI проверками. Владение текущего А64 и ветка codex/docview-rewrite сохраняются; Б не получает новую независимую ветку. Обновление задания само по себе не запускает остановленные процессы.
[Review](docs/audits/agent-a-unified-send-export-64-2026-10-21/coordinator-review-2026-10-22.md). Чёрный край TIFF остаётся OPEN; не выдавать диагностику за исправление. Protected/Native/cacheOFF/SQL0+120/факсы paused и модельные назначения ниже сохранены; поставку не публиковать.

---

# Дополнение А64 — чёрный край TIFF справа/снизу

22.10.2026. **А ACTIVE, codex/docview-rewrite; Б WAIT.** [Диагностика и исправление TIFF](docs/tasks/agent-a-tiff-edge-64-2026-10-22.md).
После узкой правки разрыва toolbar локализовать и исправить чёрную линию на краях некоторых TIFF. Причина пока не подтверждена: определить первый этап появления линии, не обрезать/закрашивать края и не удалять настоящее содержимое.
Затем сразу продолжить и завершить А64 — единую форму Email/Disk с редактированием как в legacy. При отсутствии воспроизводимого исходника подготовить точную диагностику и продолжить независимые части А64, не объявляя TIFF исправленным. Прежние ограничения, модельные назначения и обычный push rewrite сохраняются; дистрибутив не публиковать.

---

# Постоянные правила выбора моделей — 22.10.2026

- Агенты-исполнители — **GPT-6.1 Sol**, уровень рассуждений **high** (`gpt-6.1-sol`).
- Ревьюер — **Astra**, уровень рассуждений **medium** (обозначение пользователя «6.1 Astra»; доступный идентификатор запуска — `gpt-6-astra`).
- Применять к текущей работе и следующим заданиям, пока пользователь явно не изменит выбор моделей. Прежние назначения исполнителей с уровнем low/medium заменены этим правилом.

---

# А64 ACTIVE — исправить разрыв панели, затем завершить общую форму

22.10.2026. **А ACTIVE в codex/docview-rewrite**, Б WAIT. [Дополненное задание А64](docs/tasks/agent-a-unified-send-export-64-2026-10-21.md).
Сначала устранить большой пустой промежуток между основной панелью и командами изображения: они должны идти подряд слева, а не в двух равных колонках. Проверить широкое окно и overflow на узком.
**После этого сразу продолжить А64, без ожидания нового задания:** одна форма Email/Disk как в legacy, разные шапки, общее тело и обязательное редактирование с фактическим результатом в файлах/вложениях. Сдача toolbar на 6c4ba80d не завершает А64.
Обычный push rewrite разрешён, новая ветка не нужна. Промежуточный commit панели не означает переход в WAIT. После полной сдачи А64 — review. Protected/Native/cacheOFF/SQL0+120/факсы paused сохраняются; дистрибутив не публиковать. Публикация инструкции сама по себе не запускает внешний процесс агента.

---

# А64 ACTIVE — единая форма Email / выгрузки на диск как в legacy

21.10.2026. **А ACTIVE A64 в codex/docview-rewrite**, без новой ветки; **Б WAIT**. [Задание](docs/tasks/agent-a-unified-send-export-64-2026-10-21.md).
Прямое уточнение пользователя: это ОДНА форма, меняется шапка (получатели Email / папка Disk); общая рабочая область и обязательное редактирование изображений перед отправкой/выгрузкой — интерфейсно и логически как в legacy. Два отдельных похожих окна и косметическая стилизация не выполняют задачу.
А единолично владеет необходимыми form/editor integration/output/mail changes; ordinary push rewrite разрешён. Базовый product А63 принят, не откатывать. Целевые actual GUI проверки обоих режимов разрешены, без реальных писем/production writes/Full/soak. Protected host не читать/менять/хешировать; факсы paused, Native/cacheOFF/SQL0+120/lifetime/focus сохранить. Дистрибутив не публиковать.
Этот блок заменяет WAIT_NEXT_TASK ниже. После сдачи — coordinator review; публикация не запускает внешнего агента.

---

# А63 принят в проверенном объёме — ожидание следующего задания

21.10.2026. **А WAIT_NEXT_TASK, Б WAIT**. [Заключение координатора](docs/audits/memory-source-review-63-2026-10-21/coordinator-review.md): reviewed `a9afc2d2`, product `668e46a6`; блокирующих замечаний по А63 не найдено. R63-01/02/03/04 приняты в указанном scope, live acceptance/A61/прочие ограничения остаются OPEN. Старое ACTIVE А63 ниже — история; работу автоматически не продолжать.
Изменения уже в codex/docview-rewrite, новый merge/ветки не требуются. Дистрибутив не публиковать без отдельного запроса. Protected/факсы/SQL0+120/Native/cacheOFF/сохранность local work сохраняются. Публикация статуса не запускает внешнего агента.

---

# А63 — исправления снимков TIFF/PDF после review

20.10.2026. **А ACTIVE A63 непосредственно в codex/docview-rewrite**, без новой ветки; **Б WAIT**. [Текущее задание](docs/tasks/agent-a-memory-source-review-fixes-63-2026-10-20.md) · [Review](docs/audits/memory-source-review-63-2026-10-20/coordinator-review.md).
База `46e2c9080fb2fcc0a2c9f7c97449a48f0dde6b80`. Приоритет: восстановить compatible read/уведомление при устаревших DB size/pages; стандартный профиль больших snapshots; причина и исправление PDF child-random-page regression; проверяемые bytes/budgets/release в диагностике. Одно лишь DB size/page mismatch не доказывает устаревшую реплику; строгость записи и подтверждённую invalidation сохранить.
А единственный владелец необходимых source/session/decoder/IPC/config/diagnostics правок. Обычные commits/push rewrite разрешены. Узкие изолированные проверки разрешены, без Full/soak/production writes; дистрибутив не публиковать. Protected/факсы/SQL0+120/cacheOFF/Native/сохранность local work и текущая поставка сохраняются. A61 gaps отдельно OPEN.
Этот блок и А63 имеют приоритет над историческим ACTIVE A62 ниже; старое задание сохраняет остальные границы. После итогового push — coordinator review. Публикация не запускает внешний процесс агента.

---

# A62 — исходные TIFF/PDF в памяти, без дискового кеша

19.10.2026. **А ACTIVE A62 непосредственно в codex/docview-rewrite**, новая ветка не нужна. [Задание](docs/tasks/agent-a-memory-image-source-62-2026-10-19.md): точный неизменяемый снимок сжатых исходных bytes в RAM, общий lifetime для просмотров/миниатюр, ограничение памяти, освобождение source file после admission, отсутствие page-triggered SQL и повторных чтений с шары. Никаких временных исходников или скрытого spill на диск. Native — основной backend; FullPageCacheEnabled=false сохранить. **Б WAIT**. [Review](docs/audits/imaging-review-62-2026-10-19/coordinator-review.md): новые TIFF/PDF/RGB изменения приняты scoped; старые A61 menu gaps остаются OPEN, не объявлять их закрытыми. А единолично владеет необходимыми source/session/IPC/decoder/composition изменениями по A62; целевые изолированные проверки разрешены, без Full/soak/production writes. Ordinary push rewrite разрешён; protected/факсы/SQL120/SQL0/сохранность local work и состав поставки сохраняются. Дистрибутив сейчас не публиковать. Это назначение имеет приоритет над историческим ACTIVE A61 ниже; публикация не запускает внешний процесс агента.

---

# Постоянные правила — уточнение пользователя 19.10.2026

- Основной механизм обработки TIFF — **Native**. Для основных сборок, проверок и публикаций явно задавать `DocViewTiffBackend=Native`. Managed использовать для дополнительных проверок совместимости или по отдельному заданию. Это правило имеет приоритет над прежними указаниями основного Managed ниже.
- В `<summary>` не оставлять обозначения этапов и заданий вроде B01/B09: описывать назначение и действующий контракт кода без истории распределения работ.

---
# А61 — меню отдельного просмотра Ctrl+W

14.10.2026 19:26 МСК. Пользователь уточнил: меню **окон просмотра документа, открытых через Ctrl+W**, должно соответствовать меню главного окна в части действий с конкретным документом; сверять legacy. **А ACTIVE**, работает непосредственно в **codex/docview-rewrite**; новая ветка не нужна. После завершения текущего POSTMERGE60-NOGUI перейти к [А61](docs/tasks/agent-a-ctrlw-document-menu-61-2026-10-14.md), без повторения уже законченной проверки. Б ожидает. А единолично владеет необходимыми Ctrl+W host и общими menu modules для этой задачи. Запрет прежнего postmerge-задания на новые menu changes заменён этим явным поручением; остальные ограничения сохраняются. Для новой UI-задачи разрешена только целевая изолированная Ctrl+W проверка, сам postmerge60 остаётся без GUI. Факсы/protected/SQL0+120 сохранить. Публикация задания не запускает агента.

---

# Merge60 выполнен — А проверяет integration без GUI

14.10.2026. Merge **50c8f32eb3f02740fd223ef0f2294ab8c14e2ba6**. R60-I01/R60-B04 закрыты в проверенном объёме. **А ACTIVE POSTMERGE60-NOGUI непосредственно в codex/docview-rewrite**, обычные commits/push для узких integration fixes разрешены; новую ветку не создавать. **Б WAIT_POSTMERGE60**. Новую product работу в старых agent ветках60 не вести. [Задание А](docs/tasks/agent-a-postmerge-60-nogui-2026-10-14.md) · [Review](docs/audits/merge60-2026-10-14/coordinator-review.md). Проверить поздний SMTP commit на actual merge только fake transports, без реальных писем/GUI/production SQL. Полная legacy parity и live gates остаются OPEN. Protected/факсы/SQL0+120/профиль поставки сохранены. Этот блок имеет приоритет над прежними ACTIVE/HOLD ниже. Публикация задания не запускает внешние процессы.

---

# Review A60 — доработки в прежней ветке

14.10.2026. А **ACTIVE A60-REVIEW-FIXES** в codex/agent-a-60-2026-10-14. Reviewed c5d30846 / product83ebb926: три замечания — отмена eager Scanner discovery обычной навигацией, несогласованные tree/grid при timeout папки, деградация миниатюры после поворотов и LRU eviction. А исправляет их до приёмки, сохраняя готовый row-selection и остальные изменения. **Б продолжает B60** в своей ветке; product paths сейчас не пересекаются, menu hooks по прежнему handoff. Merge не выполнен. Protected/факсы/SQL120/публикационный профиль и ownership60 сохраняются.

[Исправления А](docs/tasks/agent-a-review-fixes-60-2026-10-14.md) · [Review](docs/audits/agent-a-review-60-2026-10-14/coordinator-review.md)

---

# Этап60 ACTIVE — А: Сканер/миниатюры/строки; Б: меню/SignalR

14.10.2026, поручение пользователя10:47 МСК. **А ACTIVE A60** в **codex/agent-a-60-2026-10-14**: «Сканер» как раскрываемая папка, файлы выбранного каталога, синхронный поворот только целевой миниатюры и страницы, row selection без cell-focus scroll jump. **Б ACTIVE B60** в **codex/agent-b-60-2026-10-14**: полный legacy context-menu parity списков и причина/исправление исчезновения SignalR форм; учитывать пользовательское IE=Edge и кроссбраузерность. WAIT60 отменён. Единственный владелец общих list host/selection файлов — А; Б подключает menu modules через exact handoff А. Browser/ElectronicForms и menu composition — Б. Полный ownership обязателен. Целевые GUI проверки разрешены, общий стенд последовательно, без Full/soak. SQL0 на page/focus/rotation, shared cancellation fix59, protected, fax pause, central SQL120 и публикационный профиль сохраняются. Product push только в свою ветку, не integration/main. Публикация заданий не запускает внешних агентов.

[Задание А](docs/tasks/agent-a-scanner-rotation-row-60-2026-10-14.md) · [Задание Б](docs/tasks/agent-b-menus-signalr-60-2026-10-14.md) · [Ownership](docs/tasks/parallel-60-2026-10-14.md)

---

# Этап60 — postmerge59 принят, отдельные ветки подготовлены

14.10.2026. Source база **6e94865cfe9d7f8b95b262accd830cb07e136969**, включая уже объединённое оформление Legacy/Light/Dark. **А WAIT_ASSIGNMENT60** в **codex/agent-a-60-2026-10-14**. **Б WAIT_ASSIGNMENT60** в **codex/agent-b-60-2026-10-14**. Пользователь попросил создать ветки; новых продуктовых заданий пока нет. Старые ACTIVE59/postmerge поручения завершены и автоматически не продолжаются. В integration/main/старые agent ветки новую работу не вносить; прежнее узкое разрешение postmerge push в integration закончено. Локальную работу сохранять, без reset/clean/force. После назначения задачи — обычный push только своей ветки; ownership задаётся отдельным поручением, до него shared files не менять. Факсы paused, protected host, central SQL120, base-only thumbnails, SingleInstance, актуальный профиль поставки и все постоянные ограничения сохраняются. Production SignalR/live SQL gates остаются OPEN. Эта публикация не запускает внешних агентов.

[Review](docs/audits/postmerge-review-60-2026-10-14/coordinator-review.md) · [Ветки](docs/tasks/parallel-60-2026-10-14.md)

---

# Merge59 выполнен — А проверяет integration без GUI

13.10.2026. Merge **2ac7beeeff43f581cb62dff66932e09aca1ecd42**. **А ACTIVE A-POSTMERGE59-NOGUI** непосредственно в **codex/docview-rewrite**: приоритетно проверить/исправить отмену общей начальной загрузки изображения, затем combined build/focused regressions. Обычные commits/push в integration разрешены только для этого задания; новую ветку не создавать. **Б WAIT_POSTMERGE59**, старые agent ветки59 завершены, новых product commits в них не делать. Исходный production SignalR incident и live SQL acceptance остаются OPEN. Это интеграция текущих результатов, не полная приёмка. GUI/Full/soak в postmerge59 не запускать. Protected/факсы/SQL120/профиль поставки сохраняются. Публикация задания не запускает внешних агентов.

[Задание А](docs/tasks/agent-a-postmerge-59-nogui-2026-10-13.md) · [Review](docs/audits/merge-59-2026-10-13/coordinator-review.md)

---

# Уточнение59/2 — А ACTIVE SQL и поворот страницы; Б ACTIVE UI/формы

13.10.2026 18:23 МСК. **А [SQL-PAGE-ROTATION-59](docs/tasks/agent-a-sql-page-rotation-59-2026-10-13.md)** в codex/agent-a-sql-59-2026-10-13: данные отображения один раз при загрузке изображения; **выбор любой миниатюры/показ страницы —0 SQL**, включая первую непросмотренную страницу и возврат фокуса. Поворот только выбранной страницы. Старое WAIT А отменено, прежние per-page DB rechecks заменены новым пользовательским read/display lifecycle; fresh write preflight сохраняется.

**Б продолжает семь UI59 пунктов** в codex/agent-b-ui-forms-59-2026-10-13. [Обязательный ownership](docs/tasks/ownership-ui-sql-59-2026-10-13.md): А sole editor всех PreviewViewModel/DocumentEditorViewModel (кроме protected host) и SQL/display session contracts; Б sole WPF/UI editor. B navigation shared-core fixes идут точным patch А, focus/WPF fixes А — точным patch Б. Широкое прежнее B59 владение этими A-файлами отменено. [Trace review](docs/audits/sql-page-navigation-59-2026-10-13/trace-review.md). Целевые GUI проверки разрешены обоим, no Full/soak. Protected/факсы/SQL120/поставка и сохранность local work без изменений. Integration не править; внешние процессы публикацией не запускаются.

---

# Текущий этап59 — Б исправляет UI/формы, А ожидает SQL-задание

13.10.2026 18:11 МСК. [План59](docs/tasks/parallel-ui-sql-59-2026-10-13.md) имеет приоритет над прежними назначениями ниже. **Б ACTIVE [UI/FORMS-59](docs/tasks/agent-b-ui-forms-59-2026-10-13.md)** в **codex/agent-b-ui-forms-59-2026-10-13**. **А WAIT_USER_SQL_TASK** в **codex/agent-a-sql-59-2026-10-13**: пользователь даст задание позже; SQL сейчас не начинать. Общая source база `5ee360ab437feb4842ca4142fa72fcf9b26d2619`.

Б получает также прежние A-owned UI/composition/scanner/grid файлы только по B59; А их не меняет. Обычные push своего scope; integration/main/старые ветки не место новой работы. Прежнее разрешение А на postmerge push в integration прекращено. GUI разрешён Б для целевых B59 проверок. Protected host/факсы/SQL120/SingleInstance/base-only thumbnails и актуальный профиль поставки сохраняются. [Технический разбор лога](docs/audits/ui-regressions-59-2026-10-13/log-triage.md). Публикация не запускает внешних агентов.

---

# Состав публикации — прямое указание пользователя 13.10.2026

Последнее указание пользователя: дополнительно собрать тот же Native TIFF состав с общим private runtime в папке `Runtime`, одним для DocView, ImagingWorker и LegacyBrowserHost; apphost использует относительный путь к этой папке. Предыдущая поставка с системным .NET 10 Desktop Runtime x64 по стандартному пути `C:\Program Files\dotnet` сохраняется отдельно. Включать ImagingWorker и только LegacyBrowserHost; BrowserHost и DeploymentProbe не включать. Папку `deployment` полностью исключить из поставки, включая скрипты и документацию. Эти уже заданные параметры повторно не подтверждать. Инструменты deployment остаются в репозитории для разработчиков.

# Merge58 выполнен — А проверяет integration без GUI

13.10.2026. Merge **`8b4dbf8b3941aa9e6937eeef05903457d4da4a65`**, tree `6effe804fc802fc267eff23717a37b61201c0f12`, [review](docs/audits/merge-58-2026-10-13/coordinator-review.md). R58-01/02/03 закрыты в проверенном объёме. **А ACTIVE [A-POSTMERGE58-NOGUI](docs/tasks/agent-a-postmerge-58-nogui-2026-10-13.md)** непосредственно в **codex/docview-rewrite**, без новой ветки. Только проверка actual merge/build и необходимые минимальные integration fixes; GUI не повторять. **Б WAIT_POSTMERGE58**. Старые agent ветки57 завершены; новые product commits в них не делать.

SQL при перелистывании (PAGE-NAV-SQL-59) — **следующий этап по указанию пользователя**, сейчас не исправлять и не объявлять закрытым. Факсы/protected/SQL120/Managed/cacheOFF/SingleInstance/PUB-COMPOSITION-01 сохраняются. Runtime/production ограничения — в review. Исторические назначения ниже при конфликте не действуют. Публикация не запускает внешних агентов.

---

# Б58 принят — А завершает интеграцию и итоговую проверку

13.10.2026. [Итоговый review Б58](docs/audits/premerge-review-58-2026-10-13/agent-b-final-review.md) имеет приоритет над историческими блоками ниже. **Б WAIT_A_FINAL_COMBINED_VALIDATION**: workflow дополнение закрыто, новых исправлений не назначено. Reviewed HEAD `07362c5bb59611ed677d33fa6c16449632ae12a9`; окончательный source/helper pin **`6722a1f8c394a38494937ad2d526c72dccef6e4f`**.

**А продолжает A58 в прежней ветке**: проверить финальную сборку с уже применённым в А d501e429b056f21614de4012a0362c23984444b0 точным handoff `docs/handoffs/agent-b-58/browser-icon-projects.patch` к обоим browser .csproj (ApplicationIcon + EmbeddedResource LogicalName `DocView.Browser.Icon`). В А d501e429 записи обоих проектов проверены, повторно применять patch не нужно. Затем финальный pinned combined check А + Б6722 и отчёт A58. Proof Б использует А1a9, не последующие изменения Аcd940. 40 targeted tests и MSHTML owner/popup icons приняты по evidence; Chromium runtime NOT_RUN. Product merge пока не выполнен. Ownership/protected/SQL120/fax/PUB-COMPOSITION-01 сохраняются; эта публикация не запускает внешние процессы.

---

# Review Б58 — основные исправления приняты, workflow дополнение

13.10.2026. [Review Б58](docs/audits/premerge-review-58-2026-10-13/agent-b-followup-review.md): R58-03 закрыт scoped, основные B panel producers приняты. **Б ACTIVE [узкое дополнение58](docs/tasks/agent-b-workflow-panel-followup-58-2026-10-13.md)**: actual routes в ElectronicFormCreationViewModel/EditorViewModel, затем native icon handoff по новому A1a9b5379d9f8507a2cdad4fc77ac99084079fa68. А продолжает своё58 и итоговую combined validation после нового B pin. B reviewed cb56079f0525fddf9d2c1967846d845542d1f2cf, source/helper afa4c159228096f14d40678bca0d00320ac85a8b; его evidence использовал старый A6ffa, не новое A implementation. Signature producer — DocumentSignaturesViewModel (Active), не panel VM. Ветки/ownership прежние; merge не выполнен. Факсы/protected/SQL120/PUB-COMPOSITION-01 сохраняются. Внешние процессы этой публикацией не запускаются.

---

# Review58 — merge пока заблокирован, исправления в прежних ветках

13.10.2026. [Review58](docs/audits/premerge-review-58-2026-10-13/coordinator-review.md): source-confirmed R58-01 stamp refresh не подключён к UI queue; R58-02 panel routes/standalone registration незавершены; R58-03 fragment builder/router расходятся. **А ACTIVE [A58](docs/tasks/agent-a-premerge-corrections-58-2026-10-13.md)**, **Б ACTIVE [B58](docs/tasks/agent-b-premerge-corrections-58-2026-10-13.md)**. Ветки прежние57, работа возобновлена только для исправлений58; после отчёта новый review. Product merge НЕ выполнялся. А shared UI/composition/panels и ElectronicFormWorkflowWindow panel lifecycle; Б producers/display/URL/native. Validation на exact pinned combined snapshot, без импорта чужих product файлов в свои commits; финальный scoped combined прогон А. Protected/SQL120/base-only/fax pause/PUB-COMPOSITION-01 сохраняются. Integration/main/чужие ветки не менять. Публикация задания не запускает внешних агентов.

---

# Дополнение57/5 — обязательный выбор состава поставки

13.10.2026 12:56 МСК. Перед публикацией дистрибутива спросить пользователя, включать ли **BrowserHost, LegacyBrowserHost, Runtime и deployment**, каждую опцию отдельно. Уже заданный пользователем состав этой поставки/действующий профиль повторно не подтверждать. **Без Runtime означает установленный системный .NET 10 Desktop Runtime x64** и соответствующую framework-dependent сборку всех включённых процессов, а не удаление папки из private-runtime пакета. [Полное общее требование PUB-COMPOSITION-01](docs/tasks/publication-composition-requirements-2026-10-13.md). Это не запрос разрешения на обычные build/test/Git push и не команда публиковать сейчас. Общие publish/build изменения у А, browser handoff у Б; текущие задачи/ветки сохраняются.

---

# Дополнение57/4 — электронные формы назначены Б

Пользователь13.10.2026 11:58: **Б [B57-05…07](docs/tasks/agent-b-electronic-forms-57-2026-10-13.md)** исправляет неработающие buttons/links без SignalR, исчезновение формы после загрузки с SignalR и initial GET URL/params parity с legacy. Связь исчезновения с постоянным соединением — гипотеза; установить фактический close/dispose/navigation/exit инициатор.
Обновлённое ownership [план57](docs/tasks/parallel-scanner-pdf-sql-57-2026-10-13.md): Browser/ElectronicForms behaviour/native files Б; А MainWindow/surfaces/composition/csproj и NativeBrowserWaitProjection/DesktopPageLoadObservation, panel cursor/иконки. A native browser icon/cursor hooks применяет Б через exact handoff, не параллельная правка. После main Loaded SignalR не включает wait. Все предыдущие57задачи сохраняются, ветки прежние. Факсы/protected/SQL120 ограничения прежние.

---

# Дополнение57/3 — подпись снята, изображение не обновлено

Пользователь13.10.2026 11:31 сообщил о stale image после снятия подписи со штампом. **Б ACTIVE [B57-04](docs/tasks/agent-b-stamp-removal-refresh-57-2026-10-13.md)** в своей нынешней ветке. Core signature producer/preview/overlay invalidation у Б; А применяет необходимый WPF/MainWindow handoff. Подтверждённое снятие обновляет full-frame/ROI без F5; base-only thumbnails сохраняются. Причина/actual fix ещё не подтверждены. Остальные57/2 задачи и ветки/ownership сохраняются.

---

# Дополнение А57/2 — 13.10.2026 11:25 МСК

А в текущей ветке дополнительно выполняет [A57-06…09](docs/tasks/agent-a-shell-cursor-variants-57-2026-10-13.md): исходная иконка DocView в windows/tray, крестик main только сворачивает, явный Exit в main menu/tray завершает; курсор ожидания только над загружаемой панелью при свободной навигации; legacy glyph + одна дата в вариантах, images descending creation date, electronic form last.
**Изменение общего cursor теперь прямо разрешено А в узком scope panel ownership:** DatabaseWaitCursor/UI/native projection и необходимое additive owner routing DatabaseActivity. Счётчики/cleanup сохранить, DatabaseAwareDeadline/CommandTimeout120 frozen. Б эти shared files не меняет, новые producer hooks только exact handoff. Это уточнение выше прежнего запрета frozen cursor в57 и исторических глобальных DB cursor правил. [Обновлённый план57](docs/tasks/parallel-scanner-pdf-sql-57-2026-10-13.md). Прочие задачи/ветки/ограничения57 и fax pause сохраняются.

---

# Текущие задания revision57 — 13.10.2026

Пользователь считает merge выполненным. Postmerge HEAD **9b1643a2680d313c4e9d768225d5fd3e19abceb1** принят как общая база новых веток; [scoped review/замечания](docs/audits/postmerge-review-57-2026-10-13/coordinator-review.md). Координатор Windows/GUI не запускал.
- **А ACTIVE A-SCANNER-UI-57**, **codex/agent-a-scanner-ui-57-2026-10-13**, [задание А](docs/tasks/agent-a-scanner-ui-57-2026-10-13.md): «Сканер» как сам корень без дублирования UNC, полное рекурсивное чтение дерева без lazy load, единый стиль/профиль колонок/сортировки всех основных document lists, справа ничего при0/>1 selection, левый поворот и отдельная edit icon.
- **Б ACTIVE B-PDF-NAVIGATION-SQL-57**, **codex/agent-b-pdf-navigation-sql-57-2026-10-13**, [задание Б](docs/tasks/agent-b-pdf-navigation-sql-57-2026-10-13.md): исправить keyboard selection rollback, установить/исправить повторную визуальную загрузку PDF miniatures и продолжить оставшуюся SQL оптимизацию с actual executor counts.
[План57 и исключительное владение](docs/tasks/parallel-scanner-pdf-sql-57-2026-10-13.md) выше прежних A55/A56 ACTIVE/B WAIT/integration-write назначений. А surfaces/Commands/icons/scanner/lists; Б lanes/state/cache/workers/SQL. Protected host/frozen timeout/cursor unchanged, факсы paused. Ordinary push только своей новой ветки; integration/main/чужие refs read-only. Сохранить local/untracked/experiments; no force/reset/clean/rebase. Б не должен продолжать прямые product commits в integration. Публикация не запускает внешние процессы.

---

# Уточнение56 revision2 — 12.10.2026 22:25 МСК

**А выполняет исправления миниатюр сейчас**, вместе с текущей A55 проверкой merge, непосредственно в **codex/docview-rewrite**. [A-THUMBNAIL-SQL-56](docs/tasks/agent-a-thumbnail-sql-56-2026-10-12.md) передан А целиком; это разрешённое расширение product scope, не только minimal integration defects. Новую ветку для А не создавать и завершения review для начала этой доработки не ждать.
**Б WAIT_POSTMERGE55**. [B-SQL-OPTIMIZATION-56](docs/tasks/agent-b-sql-optimization-56-2026-10-12.md) — общий анализ и оптимизация остальных DB обращений после принятия итогового состояния с исправлениями А и выделения Б отдельной ветки.
[План56 revision2](docs/tasks/parallel-sql-optimization-56-2026-10-12.md) заменяет прежнее распределение22:16. Доступ/версия/копии проверяются при загрузке изображения; rotations пакетно по недостающим видимым страницам; миниатюры без повторных DB проверок. Все product стыки этого пакета сейчас у А, frozen timeout/cursor и protected host сохраняются. Факсы paused. Старые ссылки B56/A56 ниже исторические и ведут к переназначенным задачам. Публикация не запускает процессы.

---

# Следующий этап56 — задания поставлены в очередь, 12.10.2026 22:16 МСК

[План56 и границы](docs/tasks/parallel-sql-optimization-56-2026-10-12.md): **сначала принять A55, затем создать отдельные ветки от принятой integration базы, только затем начинать оптимизации**. Сейчас А продолжает A55 в codex/docview-rewrite, Б WAIT_POSTMERGE55; новые ветки пока не созданы.
Б получает [B56](docs/tasks/agent-b-thumbnail-sql-56-2026-10-12.md): проверки доступа/версии/архивных копий только при загрузке изображения; rotations группой для недостающих видимых страниц; thumbnail render/cache-hit без SQL, resize без повторного decode. Это прямое уточнение пользователя выше прежних обязательных per-thumbnail DB rechecks, только в указанном scope.
А после разделения получает [A56](docs/tasks/agent-a-sql-optimization-56-2026-10-12.md): анализ и оптимизация остальных DB обращений вне content/thumbnail ownership Б. Одни physical files не менять параллельно. Central120/cursor/receipt/write contracts, protected host и fax pause сохраняются. Публикация только docs; текущая проверка merge не завершена этим назначением.

---

# Merge55 — А проверяет объединение, Б ожидает

Merge **fc66573c4af99e7753f2eff55d845eb6f3038084**, tree **85da904829ae2a9b478c4f4ed61ced8e54908d57**, опубликован в codex/docview-rewrite вместе с актуальными coordinator docs. [Review](docs/audits/merge-55-2026-10-12/coordinator-review.md): прежние R53/R54 blockers закрыты scoped; общий runtime ещё требует проверки.
**А ACTIVE [постпроверка55](docs/tasks/agent-a-postmerge-55-2026-10-12.md)** непосредственно в **codex/docview-rewrite**, без новой ветки: согласованная сборка, targeted tests/SQL и один конечный48-page combined scenario. Разрешены обычные commits только minimal integration corrections и отчёта; новые features/весь backlog не назначены. **Б WAIT_POSTMERGE55**. Старые agent branches больше не место новой product работы.
Факсы/close122 paused, protected host не читать/менять, local/untracked сохранять. Central SQL120/frozen policy/cursor/default Managed/cacheOFF/console/SingleInstance прежние. No force/reset/clean/rebase/main/legacy/чужие refs. [State](docs/tasks/coordination-state.json). Старые назначения ниже исторические при конфликте; публикация не запускает процессы.

---

# Параллельная работа А54/Б54 — 12.10.2026 21:18 МСК

По поручению пользователя **А ACTIVE [SQL receipts A54](docs/tasks/agent-a-sql-receipts-54-2026-10-12.md)** в прежней ветке:10 явно перечисленных файлов,18 кандидатов, non-fax подтверждение результата после записи и targeted tests. Прежний WAIT А отменён для этого scope. **Б продолжает только B54 thumbnail transient retry**; A54 paths ему не менять. Central SQL120 и frozen policy/cursor прежние.
A53 принят отдельно: pin7bbb304cf63c0959a4eda119d3ebc7adfe93745b. A54 не становится автоматическим блоком ближайшего merge: координатор может объединить этот принятый pin с reviewed B54, оставив незавершённый A54 в его ветке. А работает отдельными commits; не merge/rebase/integration/main. Полная ownership/проверки/отчёт в задаче. Факсы/close122 paused, protected host не читать/менять, local/untracked сохранить. Публикация не запускает процессы.

---

# Review54 — А принят scoped, Б исправляет transient retry, 12.10.2026

[Review A53/B53](docs/audits/premerge-review-54-2026-10-12/coordinator-review.md): прежние R53 исправлены scoped, найден новый R54-01 — медленные transient ошибки повторяются внутри одного demand и могут не дать завершиться thumbnail pump. **Б ACTIVE [B54](docs/tasks/agent-b-transient-thumbnail-corrections-54-2026-10-12.md)** в прежней ветке; **А WAIT_FOR_B54_REVIEW**, новых product задач нет. Merge пока не выполнен; integration не менять. Прежние stop/assign53 заменены только этим порядком. SQL120 только central, frozen зависимости/ownership сохраняются, факсы/close122 paused, protected host не читать/менять. Не повторять Full/GUI48/corpus; публикация не запускает процессы.

---

# Review53 — два исправления перед merge, 12.10.2026

SQL120 задаётся только централизованно в общем исполнителе БД; R53-01 исправляет внешнюю преждевременную отмену, не добавляет120 в сервисы/формы. Уточнение пользователя20:10 включено в review/A53.

[Результат review A52/B52](docs/audits/premerge-review-53-2026-10-12/coordinator-review.md): MERGE_BLOCKED. А — [SQL120 outer budgets](docs/tasks/agent-a-premerge-corrections-53-2026-10-12.md), Б — [editor thumbnail retry state](docs/tasks/agent-b-premerge-corrections-53-2026-10-12.md). Работа возобновлена в тех же ветках, прежний stop-after-report снят только для этих исправлений. А разрешён один неизменённый pinned import DatabaseAwareDeadline.cs по заданию53; owner Б, policy/API frozen. Остальной ownership52 сохраняется. Не merge и не писать integration/main. Факсы/close122 paused, protected host не читать/менять. Старые original dispatcher/foreground/domain gates не переобъявлены PASS и не запускают новое широкое расследование. Публикация заданий не запускает процессы.

---

# Дополнение B52-RETRY — цикл миниатюр, 12.10.2026

Б: приоритет P1 в текущей ветке — [разбор нового лога и обязательное исправление retry/layout цикла](docs/audits/thumbnail-focus-loop-2026-10-12/triage.md). 49 одинаковых PageCountMismatch за5s, viewport4↔5. Дополнение включено в B52; ownership, SQL120, frozen зависимости и остальные задания сохраняются. Причину исходного расхождения числа страниц не считать установленной. Product исправление и actual GUI проверка ещё предстоят.

---

# Общее требование DB-SQL-TIMEOUT-120 — 12.10.2026 18:01 МСК

**Timeout выполнения всех SQL-команд по умолчанию —120 секунд (CommandTimeout).** Включая текстовые запросы/batches и хранимые процедуры, reader/scalar/nonquery и транзакционные пути. [Полный контракт, внешние deadlines, владелец и проверки](docs/tasks/database-command-timeout-120-2026-10-12.md).
Б реализует общий default в DataAccess и аудит внешних20/30s ограничений дополнительно к B52; А применяет нужные изменения в своих owned маршрутах через exact handoff. Случайный короткий outer timeout не должен обесценивать120s; user cancellation/close сохраняются. Connect Timeout отдельный, изменения только его недостаточно. Frozen cursor API и прочие ограничения52 неизменны.

---

# Текущие задания revision52 — 12.10.2026 17:41 МСК

Пользователь поручил выдать новые задания в **тех же ветках** после review. [Общий план52 и точное владение](docs/tasks/parallel-completion-52-2026-10-12.md) выше прежних assignment/WAIT.
- А: [A52 desktop completion](docs/tasks/agent-a-desktop-completion-52-2026-10-12.md), codex/agent-a-forms-ui-2026-10-12: общий page/DB cursor wiring, новый WPF dispatcher-paused incident, фактический child foreground.
- Б: [B52 thumbnail completion](docs/tasks/agent-b-thumbnail-completion-52-2026-10-12.md), codex/agent-b-found-tiff-2026-10-12: полный production viewer/editor маршрут base-only миниатюр, session/cache/filter/scheduler, три failing tests и actual GUI.
Известные B51 стыки прямо переданы Б — не ждать повторного ownership разрешения. А разрешён только неизменённый pinned перенос двух B cursor files из65bd17202baab049b58a4ec9799bb747519ffe77 по плану; owner Б, API frozen. Иные чужие product files/moving branches не импортировать. Все paths и gates — в плане.
Обычный push каждого в своей текущей ветке; merge/main/integration запрещены агентам. Protected host не читать/не менять, local/untracked сохранить, факсы и старый close122 paused. Новый WPF incident А52 — отдельный scope. [Review](docs/audits/parallel-completion-52-2026-10-12/coordinator-review.md) не объявляет runtime PASS. После новых отчётов остановиться до review; публикация документов не запускает процессы.
Ниже история: при конфликте действует revision52.

---

# Уточнение revision51 — миниатюры без слоёв, 12.10.2026 15:32 МСК

[Задание B51](docs/tasks/agent-b-thumbnails-base-only-51-2026-10-12.md) обязательно дополнительно к B50. Пользователь утвердил исключение DB stamps и наложенных TIFF/Wang/PDF/draft annotations из миниатюр. Впечатанные отметки остаются частью базы. Full-view/редактирование слоёв/печать/export/save сохраняют слои. Б исправляет также полную перезагрузку миниатюр при resize; точные дополнительные owned paths перечислены в B51 и исключены из scope А. Другие назначения/ветки/ограничения revision50 сохраняются; при конфликте действует это новое уточнение. Координатор публикует только задания, product-реализация и её проверка ещё предстоят.

---

# Текущая работа — revision50, две отдельные ветки, 12.10.2026 14:39 МСК

Пользователь поручил разделить агентов. [Общий plan и исключительное владение](docs/tasks/parallel-forms-found-tiff-2026-10-12.md) выше всех прежних назначений.
**А — A-FORMS-UI-50**, ветка **codex/agent-a-forms-ui-2026-10-12**, [задание](docs/tasks/agent-a-forms-ui-50-2026-10-12.md): L49-01…06/08/09, browser/forms/focus/legacy panels/external folders/zoom.
**Б — B-FOUND-TIFF-50**, ветка **codex/agent-b-found-tiff-2026-10-12**, [задание](docs/tasks/agent-b-found-tiff-50-2026-10-12.md): общий вид Found списка, stuck wait cursor, TIFF/Wang/stamp read-render и достаточная диагностика без исходных TIFF.
Обе от source **8b1832f3f1c735c121bb5319a9e088c21e20da5f**. Прежний WAIT Б отменён в этом scope. Прежнее разрешение А писать product в codex/docview-rewrite **прекращено**. Ordinary push только в своей новой ветке; merge/integration остаются координатору.

L49-07 полностью передан Б. Общие DatabaseActivity/DatabaseWaitCursor и Found profiles — только Б. MainWindow.cs, browser/form/child lifecycle, UI подписей и file-folder workspace — А; точные исключения/стыки перечислены в плане. Один физический файл — один владелец, чужие файлы через exact integration request; не делать параллельные версии общего файла. Уже начатую работу/local/untracked/experiments сохранить, не reset/clean/rebase; безопасный worktree при необходимости.

**Исходные TIFF предоставить невозможно.** Б не требует их и не ждёт как gate: исправляет доказанный SourceEvidence defect, добавляет structural scalar диагностику и synthetic regressions; реальная приёмка остаётся REAL_NOT_VERIFIED до подтверждения новыми логами. Не копировать пользовательский документ в base64/hex/annotation-text dumps под видом логирования. Raw console/local-file policy сохраняется.
SignalR подключается страницей после load и никак не связан с курсором. А — page loading scope, Б — общий DB/global waiting mechanism; не создавать независимые глобальные resetters.

Целевые GUI/build/worker проверки разрешены по заданиям, без Full/profiler/soak/shared stand lock/чужого cleanup. Факсы paused, close122 отложен. Protected host blob abf9a00dd0f61be53ee2f8530d805368d6b83e76, SQL2008R2/legacy patterns/schemaOFF, default Managed/cacheOFF, независимые DS, SingleInstance и DB-WAIT-CURSOR-01 сохраняются. No production writes/ACL/registry/deployment, no force/reset/clean/rebase/main/legacy/submodule/tag changes.
Свои reports/handoffs разрешены, AGENTS/START/общий state — координатору. После сдачи остановиться до review. Публикация веток/заданий не запускает внешние процессы.
Ниже исторические назначения; при конфликте действуют этот блок и revision50.

---

# Дополнение пользователя 12.10.2026 14:22–14:25 МСК — L49-06…09 и формы

А обязательно выполняет [дополнение к текущему заданию](docs/tasks/agent-a-legacy-interaction-followup-2026-10-12.md) по [двум новым журналам](docs/audits/electronic-forms-tiff-2026-10-12/triage.md), в той же **codex/docview-rewrite**; Б WAIT.
Добавлены: поле масштаба read-only просмотра (L49-06), конкретные TIFF/Wang/access/metadata/stamp отказы (L49-07), расширение диагностики электронных форм (L49-08), курсор загрузки формы (L49-09). L49-02 теперь включает начальный отказ, скрипты и исчезновение уже загруженной формы. Первые пять пунктов сохраняются.
**SignalR соединение создаёт сама страница после загрузки; оно не связано с курсором ожидания.** Ожидание только на загрузку основного документа; connect/reconnect/heartbeat не включают и не удерживают его. Не ждать network-idle.
В scope А добавлены необходимые TIFF read/render/Wang/stamp transport/contracts исправления этих конкретных отказов; это узкое исключение из прежнего запрета imaging/stamp работ L49. Не возобновлять full fidelity/replacement/fax/close122. Целевые GUI/host/IPC проверки разрешены по заданию.
В логах подтверждены20s Navigate cancellation и два EOF примерно через10s после Loaded; причины exit/связь с SignalR пока не установлены. Диагностика должна установить причину, не выдумывать её. Raw файлы в Git не переносить.
Приоритет: текущие P1 формы/foreground и их диагностика → P1 TIFF → масштаб → прочие legacy панели/папки. Все постоянные ограничения следующего блока сохранены.

---

# Текущее назначение 12.10.2026 14:09 МСК — A-LEGACY-INTERACTION-49

По новому поручению пользователя А выполняет [пять исправлений интерфейса и взаимодействия](docs/tasks/agent-a-legacy-interaction-2026-10-12.md) **непосредственно в codex/docview-rewrite**, baseline **226297956c4ca73a895bbc35055750811e5dc09a**. Б — **WAIT_LEGACY_INTERACTION49**.
Приоритет: уход приложения на задний план после закрытия дочерних окон → скрипты электронных форм → legacy ListView вариантов → legacy подписи документа/изображения → внешние файлы и папки сканеров как legacy.

А разрешены обычные commit/fast-forward push product изменений в scope задания, focused tests и отчёта, без новой ветки. Прежние узкие postmerge-only и старые A/B ownership ограничения для этих файлов заменены этим назначением; после handoff разрешение заканчивается. Общие AGENTS/START/coordination-state остаются координатору.

**Целевые GUI/browser проверки этих пяти исправлений разрешены на стенде.** Прежнее no-GUI относится к завершённой A-POSTMERGE-INC48-NOGUI, а не к этому заданию. Не запускать Full/profiler/soak, факсы и close122. Проверка foreground не должна сама поднимать DocView перед assertion. Загруженный HTML не доказывает работоспособность скриптов; fixture не заменяет реальную проблемную форму.

[Postmerge review](docs/audits/merge-incident48-2026-10-12/coordinator-followup-2026-10-12.md): M48-01/02 приняты scoped non-GUI. Export redaction finding сохранён отдельно; новое назначение не закрывает старый незавершённый backlog.
Protected host blob abf9a00dd0f61be53ee2f8530d805368d6b83e76, local/untracked, SQL2008R2/legacy patterns/schemaOFF, cacheOFF/default Managed, SingleInstance и DB-WAIT-CURSOR-01 обязательны. Shared.Roots остаётся скрытым по решению пользователя. Raw console/local file policy последнего принятого source сохраняется.
Нет production writes/deployment, blanket registry/security edits, force/reset/clean/rebase, изменений main/legacy/submodules/tags/чужих refs. Публикация задания не запускает внешнего агента.

Все назначения ниже исторические при конфликте с этим блоком.

---

# Текущее назначение 12.10.2026 — merge INCIDENT-48, только проверка без GUI

Пользователь 12.10.2026 13:15 МСК поручил объединить оба частично завершённых пакета и поставить А проверку **без GUI-сценариев**. Merge **a5a30042281f5bee84a4ed264a7a8f772d6e0204**, tree **97ecf5cece5d00b59d8cecbd52a2ca722fde8c00** опубликован в **codex/docview-rewrite**.
Статус **MERGED_PARTIAL / NON_GUI_POSTMERGE_VALIDATION_PENDING**, не полная приёмка. [Review](docs/audits/merge-incident48-2026-10-12/coordinator-review.md).

**А — A-POSTMERGE-INC48-NOGUI**, [задание](docs/tasks/agent-a-postmerge-incident48-nogui-2026-10-12.md), работает **непосредственно в codex/docview-rewrite**. Разрешены ordinary commit/fast-forward push только minimal merge corrections, focused non-GUI tests и отчёт; новая ветка не требуется. После handoff это разрешение заканчивается.
**Б — WAIT_POSTMERGE_INC48**, текущий пакет сдан частично; новые product/validation изменения до следующего назначения не начинать.

GUI не запускать: DocView/--console, браузерные окна, UIA/FlaUI, ручные/автоматические GUI-сценарии, profiler/Full/soak/benchmark и screenshot/DPI/foreground проверки исключены. WPF/browser build, portable unit tests и headless worker/IPC checks разрешены. Существующие GUI acceptance criteria не считаются выполненными, их статус NOT_RUN_BY_USER_REQUEST.
Прежние ACTIVE/revision47/merge hold/свои отдельные ветки ниже для этого этапа исторические. Незавершённые функции и старые stamp/replacement/fidelity defects сохраняются в backlog, автоматически не реализуются.

Факсы paused, close122 отложен, protected host blob abf9a00dd0f61be53ee2f8530d805368d6b83e76 не менять. SQL/schema/cache/SingleInstance/console policies и сохранение local/untracked/experiments обязательны. Main/submodules/tags/чужие refs не менять, no force/reset/clean/rebase. Реальные DB writes/registry changes/deployment не входят в проверку. Публикация задания не означает автоматического запуска внешнего агента.

---

# Общее требование пользователя 12.10.2026 12:07 МСК — DB-WAIT-CURSOR-01

**Каждая операция, использующая обращение к БД, должна сопровождаться курсором ожидания в DocView.** Это обязательное общее требование для существующих и новых путей: чтение, запись, процедуры, поиск, справочники, загрузка/обновление, сохранение, фоновые запросы. Асинхронность и короткая длительность запроса не являются исключениями.

- Включать ожидание до начала обращения, включая открытие соединения; удерживать на время выполнения и получения результата, чтения reader и завершения транзакции/освобождения ресурсов. У составной операции не сбрасывать курсор между непосредственно следующими друг за другом DB-шагами. При ожидании пользовательского ввода без выполняющейся DB-операции курсор ожидания не удерживать.
- Восстанавливать предыдущее состояние гарантированно при успехе, ошибке, timeout, отмене и закрытии окна. Запрос отмены сам по себе не означает завершение ещё работающей операции.
- Вложенные и параллельные операции учитывать через общий механизм владения/scope или счётчик: завершение одной не снимает ожидание остальных. Не использовать независимые пары глобальных присваиваний Wait/null, способные преждевременно сбросить чужое состояние.
- Изменения курсора выполнять на UI dispatcher; охватить главное и дочерние окна приложения. Не менять курсор других приложений, не перехватывать фокус и не поднимать окна. Сохранить отзывчивость UI: курсор не требует блокировки интерфейса, синхронных SQL вызовов, .Wait/.Result или DoEvents.
- Использовать общий механизм наблюдения за DB activity и единый presentation adapter, с проверяемым покрытием всех DB entry points; не добавлять зависимость от WPF в SQL/Application/Domain. Существующие busy-состояния согласовать с ним. Не вставлять искусственные задержки ради видимости курсора.
- Приёмка: actual GUI показывает ожидание при контролируемом незавершённом DB вызове и возвращает корректный курсор после success/error/timeout/cancel; проверить вложенность, две параллельные операции с разным порядком завершения, дочернее окно и закрытие при активном запросе. Подтвердить representative read/write/background routes и полноту подключения общего механизма; один обработчик кнопки не закрывает требование.

А отвечает за общий механизм/desktop integration в своей текущей ветке и включает его в текущий пакет исправлений до сдачи. Б соблюдает требование в своём DB/stamp scope, отмечает обходящие общий механизм пути и передаёт точные места А через отчёт/координатора; общий UI/SQL executor не правит параллельно. Новое правило не расширяет ему product ownership. AGENTS/START остаются координатору. Факсы paused, protected host, ветки и остальные действующие ограничения сохраняются.

---

# Дополнение 12.10.2026 10:42 МСК — INCIDENT-48/6…9

[Новые замечания пользователя и назначение](docs/tasks/test-session-followup-2026-10-12.md) обязательны. Все четыре — А: новый документ из PDF (приоритет после crash), фокус после поиска, иконки дерева и компактная навигация страниц. Б продолжает TIFF/stamps/integrity; его файлы А не меняет. Порядок: crash → PDF save → electronic forms → search focus → tree/paging → revision47. Ветки прежние, merge нет. Остальные ограничения ниже сохраняются.

---

# Приоритет 12.10.2026 — INCIDENT-48, отказы пользовательского запуска

Сначала выполнить [приоритетное задание INCIDENT-48](docs/tasks/test-session-priority-2026-10-12.md) по [разбору приложенного лога](docs/audits/test-session-2026-10-12/triage.md), затем вернуться к revision47. Ветки прежние: А — **codex/agent-a-archive-replacement-2026-10-12**, Б — **codex/agent-b-image-fidelity-2026-10-12**.
А: UI crash DataGrid/UI Automation, затем электронные формы по фактическому URL из БД и legacy. Б: реальные TIFF annotations, DB stamps и IntegrityViolation.
Для Б снимается прежний blanket product read-only **только в явно перечисленных imaging/read-render/stamp файлах INCIDENT-48**. А сохраняет UI/forms/Program/config/SQL form-reader и save scope; Б их не редактирует. Общие физические файлы передавать через координатора, не править параллельно.
Перед изменениями получить актуальные документы своей ветки, сохранить уже сделанную работу; никаких reset/clean/rebase. Обычные commit/push только в своей ветке, merge не выполнять. Protected host, SQL2008R2/schema/rights, Managed/cache defaults, SingleInstance и console policies сохраняются. Факсы и close122 остаются отложенными.
Source review/log triage не равны runtime PASS; установить точную пользовательскую сборку и воспроизвести реальные отказы. Исходный лог/connection strings/реальные файлы в Git не публиковать. При конфликте этот блок и INCIDENT-48 выше revision47 и исторических назначений.

---

# Приоритет пользователя 12.10.2026 08:25 МСК — revision47, две отдельные ветки

Пользователь назначил А пункт1 (замена архивного изображения), Б пункт6 (качество TIFF/PDF). [План и непересекающееся владение](docs/tasks/archive-replacement-image-fidelity-plan-2026-10-12.md).
А работает **только в codex/agent-a-archive-replacement-2026-10-12**, [задание](docs/tasks/agent-a-archive-replacement-2026-10-12.md); Б **только в codex/agent-b-image-fidelity-2026-10-12**, [задание](docs/tasks/agent-b-image-fidelity-2026-10-12.md).
Обоим разрешены обычные commit/push своей ветки. Revision46 завершена; прежняя запись А непосредственно в codex/docview-rewrite больше не назначена. Б возобновлён только для fidelity47, не Full campaign.
Факсы paused. Close122 DEFERRED_BY_USER_TIMEBOX, диагностику не возобновлять. Product baseline d39c8cd35c4390089772b71376e85e2453d15c8a; Б проверяет его независимо от moving А.
Product/save code только А в границах задания; Б только свои external validation roots. Protected host blob abf9a00dd0f61be53ee2f8530d805368d6b83e76 не менять.
Нет merge/main/integration/чужих refs/tags/submodules, force/reset/clean/rebase. Не создавать master/baseline tags по историческому справочнику. Сохранять local/untracked; допускается отдельный worktree.
SQL/schema/cache/SingleInstance/CONSOLE-RAW-01 ограничения сохраняются. Все старые ACTIVE/PAUSED/ownership ниже исторические, при конфликте действует этот блок и revision47 plan.

---

# Приоритет пользователя 11.10.2026 23:00 МСК — А работает прямо в codex/docview-rewrite

**Единственная рабочая ветка агента А для revision46 — codex/docview-rewrite.** Пользователь прямо поручил в ней проверять merge, выполнять исправления и дорабатывать консоль. А разрешены обычные commits и fast-forward push непосредственно в эту ветку без дополнительного согласования; прежний запрет записи А в integration для этого этапа отменён. Main, чужие ветки, protected files, submodules/tags и запрет force/reset/clean/rebase остаются.
Новая postmerge-console ветка была создана координатором ошибочно и больше не назначена для работы. Не требовать новой ветки, PR или повторного merge для этой задачи.
Исходный merge для проверки: **5e90cdf5b997e478e3d6f13e7a3cddfb6b966baa**. Следующие документационные commits меняют задания, а не product baseline.
**B45-CLOSE-122: не более60 минут диагностики суммарно с уже потраченным временем; если причина не найдена — сохранить evidence, отметить DEFERRED_BY_USER_TIMEBOX и сразу продолжить консоль без ожидания координатора.** Смена ветки не обнуляет час. Б остаётся остановлен; факсы paused.
Локальные/untracked изменения сохранять; переход в codex/docview-rewrite без destructive checkout/reset. Не переписывать опубликованную историю.

---

# Уточнение пользователя 11.10.2026 22:51 МСК — не более часа на B45-CLOSE-122

На выяснение причины B45-CLOSE-122 отвести **не более 60 минут суммарного фактического времени диагностики**, включая чтение кода, инструментирование и ожидание прогонов. Зафиксировать время начала; если работа по этому случаю уже начата, учитывать потраченное время, не начинать новый час при смене checkout/попытки/перезапуске агента.
Если за час причина не установлена: прекратить новые диагностические прогоны, штатно завершить только собственные процессы, сохранить evidence/проверенные гипотезы/изменения и следующий конкретный шаг, отметить случай **DEFERRED_BY_USER_TIMEBOX / причина не установлена**, затем **сразу перейти к утверждённой доработке консоли без ожидания ответа координатора**.
Невоспроизведение не равно исправлению; старый failure сохранить. Не запускать длинный тест, который заведомо не укладывается в оставшееся время. Если причина установлена в пределах часа — выполнить причинное исправление и focused regression, затем консоль; срок относится к выяснению причины.
Это указание выше прежнего требования ждать устранения/объяснения close122 перед console feature. Остальные проверки merge и ограничения сохраняются.

---

# Revision46 — объединённая база по поручению пользователя, 11.10.2026 22:47 МСК

Пользователь явно разрешил merge при незавершённой проверке Б. Это отменяет прежние pre-merge HOLD revision44/45 для данного объединения; partial/fail evidence не становятся PASS.
[Review](docs/audits/merge-revision46-2026-10-11/coordinator-review.md). А работает непосредственно в **codex/docview-rewrite** по [A-POSTMERGE-46](docs/tasks/agent-a-postmerge-revision46-2026-10-11.md): проверка exact merge, приоритетная локализация/исправление B45-CLOSE-122, затем утверждённые фильтры консоли.
Б остановлен пользователем, дальнейшая Full matrix/новая поставка tools не запускаются без назначения. А владеет product/console и минимальным close diagnostic runner scope; parallel edits этих файлов нет. А разрешён обычный push непосредственно в codex/docview-rewrite для revision46; main и чужие ветки read-only.
Факсы paused. Protected host/legacy/submodules/tags, SQL patterns/schemaOFF/cacheOFF/SingleInstance/CONSOLE-RAW-01 прежние. Исторические задания ниже сохраняются для контекста, актуальный порядок — revision46.

---

# Приоритет revision45 — завершить image/output исправления перед merge

Поручение пользователя 11.10.2026 19:35 МСК. [Review и задания A-OUTPUT-CORRECTIONS-45 / B-FULL-VALIDATION-45](docs/tasks/image-output-premerge-corrections-2026-10-11.md) обязательны.
R44 Escape/menu scoped checks и Core3/3 на каждом backend приняты; Full270PASS/7ERROR/3TIMEOUT остаётся не принят, TIFF119 export отказ подтверждён на обоих backend. Merge пока не выполняется.
А: локализовать/устранить Unsupported TIFF→PDF, factual output contract, новая immutable pair. Б: independent conversion oracle, long-route gesture repeatability и приёмка новой pair, затем Full3×backend.
Те же ветки, product только А, external validation только Б. Не путать SourceAcquire с доказанной причиной held-source copy. Старые evidence immutable. Консольные фильтры только после merge и его проверки. Факсы paused, остальные постоянные ограничения сохраняются.

---

# Отложенное поручение — фильтры консоли после merge, 11.10.2026 17:05 МСК

Агенту А, проверяющему предстоящий merge, назначено [A-POSTMERGE-CONSOLE-FILTERS-01](docs/tasks/agent-a-postmerge-console-filters-2026-10-11.md): сначала отдельная проверка объединённой базы, затем удобные комбинируемые фильтры важности/SQL/длительности/подключения/текста. Статус QUEUED_AFTER_MERGE; координатор закрепит exact merge SHA и рабочую ветку при активации. До этого revision44 остаётся текущим приоритетом. Новый console scope не добавляется к pre-merge blockers, не меняет frozen packages и не разрешает агентам merge. Исторический ownership console Б заменяется на А только для активированного post-merge этапа. Факсы paused.

---

# Приоритет revision44 — pre-merge CHANGES_REQUIRED, 11.10.2026

Пользователь разрешил merge только при успешной проверке. [Review и узкие задания R44-1/R44-2](docs/tasks/image-premerge-blockers-2026-10-11.md) фиксируют два блокера: Escape commit вместо cancel и несовместимость последнего output-menu UI с runner. Merge пока не выполняется.
А исправляет стандартный GridSplitter lifecycle в preview/editor, сохраняет последний legacy visual follow-up и выпускает новую exact pair.
Б адаптирует output commands к открытым context menus и проверяет новую pair, сначала targeted pilots.
Те же ветки/ownership, product только А, external profiler только Б. Не вводить новые функции/перестановки UI до handoff. Прежние scoped PASS сохраняются со своими pins; не переносить на новый source автоматически.
Revision41–43 требования и ограничения сохраняются, текущие приоритеты — revision44. Факсы paused, protected/cache/SQL/SingleInstance/console policies прежние. Внешние процессы этой публикацией не запущены.

---

# Приоритет revision43 — продолжить после проверки промежуточных отчётов

Поручение пользователя 11.10.2026 12:38 МСК: проверить отчёты и скорректировать работу. [Review и уточнённый порядок](docs/tasks/image-review-followup-2026-10-11.md) обязательны.
А: [A-IMAGE-QUALITY-FOLLOWUP](docs/tasks/agent-a-image-quality-followup-2026-10-11.md) — наблюдаемое закрытие detail/session, завершение source detail main preview, actual publication contract, final paired quality packages.
Б: [B-PROFILING-FOLLOWUP](docs/tasks/agent-b-profiling-followup-2026-10-11.md) — current pins/status, focused physical-input pilot и state restoration, независимые quality/core modules и приёмка exact packages.
Ожидание корректировок координатора после paused checkpoint А этим назначением закрыто. Продолжать текущие ветки без merge; revision41/42 не отменены, scope/ownership прежние, приоритеты уточнены.
Revision41 packages уже доступны; WAITING_PINNED_PACKAGES_REVISION41 больше не актуален. Quality packages пока не опубликованы. Неполные серии не являются успешным сравнением.
Один файл — один владелец, product только А, external validation только Б. Факсы paused, cacheOFF/protected/SQL/SingleInstance/console ограничения сохраняются. Публикация не запускает внешние процессы.

---

# Приоритет revision42 — дополнительные задания по качеству изображений, 11.10.2026

[Общий порядок, оценка рекомендаций и ownership revision42](docs/tasks/image-quality-parallel-plan-2026-10-11.md) обязателен.
А: [A-IMAGE-DETAIL-QUALITY-03](docs/tasks/agent-a-image-detail-quality-03-2026-10-11.md) — source-detail viewport, quality downsampling и измеренные transport/cache улучшения; единственный владелец product изменений.
Б: [B-IMAGE-QUALITY-VALIDATION-03](docs/tasks/agent-b-image-quality-validation-03-2026-10-11.md) — independent quality/geometry/compatibility toolkit и external GUI/performance validation, без product edits.
**Revision41 не отменена:** А сначала выпускает frozen correction packages, затем реализует revision42; Б завершает corrections-02 и параллельно готовит новые проверки. Б проверяет immutable packages, пока А продолжает код. По три полных повтора, без новых performance corpus и default full-page cache. Native alternative уже реализована — повторно не внедрять.
Текущие ветки сохраняются, merge запрещён, факсы paused. Новые product/validation roots и порядок передачи определены общим планом. Остальные ограничения revision41 сохраняются. Публикация не запускает внешних агентов.

---

# Приоритет revision41 — исправления после проверки отчётов, 11.10.2026

А — **A-IMAGE-CORRECTIONS-02** в codex/agent-a-native-libtiff-2026-10-10: [задание](docs/tasks/agent-a-image-corrections-02-2026-10-11.md).
Б — **B-GUI-PROFILING-CORRECTIONS-02** в codex/agent-b-gui-profiling-2026-10-10: [задание](docs/tasks/agent-b-gui-profiling-corrections-02-2026-10-11.md).
Обязателен [общий порядок и ownership revision41](docs/tasks/image-profiling-corrections-2026-10-11.md); он выше исторических ACTIVE/WAIT/ownership и числа повторов ниже для этого пакета.
Продолжать текущие ветки. А владеет описанными product/build/telemetry/resize исправлениями, Б — profiler и независимой проверкой exact packages. Три полных повтора по протоколу, зафиксированному в handoff Б; прежние пять для этого пакета заменены. Никакого merge. Факсы paused, protected files и постоянные ограничения сохраняются.
Публикация заданий не означает автоматический запуск внешних агентов.

---

# Приоритет revision40.2 — общий GUI-аудит работы с изображениями

Уточнение пользователя10.10.2026 22:31 МСК: **Б ищет медленные, ошибочные и зависающие операции во всём приложении с любыми уже имеющимися поддерживаемыми изображениями**. TIFF-backend comparison — лишь отдельная часть. Существующие документы (включая119/200стр и1000стр), один большой маршрут,5полных прогонов, средние по действиям/целому и реестр дефектов с reproducer. Проверять GUI/SQL/файлы/IPC/codec/edit/save/cleanup по фактическим границам, не объявлять decoder виновником любой задержки. Новый корпус/30повторов не нужны; Б не ждёт Native для общего аудита. Ownership и fax pause прежние.

---

# Уточнение22:28 МСК:119 содержит200страниц; существующий1000-страничный документ тоже включить

Б находит уже имеющийся у агента1000-страничный документ и фиксирует фактические ID/path/hash/page count. Оба размера входят в общий маршрут из существующих документов. Metadata-only fixture не заменяет реальный TIFF; новый корпус не генерировать. Пять полных прогонов и среднее остаются.

---

# Уточнение revision40.1 — пять прогонов существующих документов

Пользователь10.10.2026 22:27 МСК упростил задачу Б: один большой GUI-сценарий из уже имеющихся документов стенда (119 и другие), **5 полных прогонов и среднее арифметическое по действиям/маршруту**. Новый нагрузочный корпус, обязательные30повторов/p95/CI/soak не требуются. Для Managed/Native — одинаковый маршрут,5прогонов каждого, пакеты от одного source. [Актуальное задание Б](docs/tasks/agent-b-gui-profiling-01-2026-10-10.md) заменяет прежний profiling scope. TIFF implementation/correctness задача А и default Managed не меняются. Windows-прогоны выполняет Б; coordinator их не запускал.

---

# Текущий порядок revision40 — Native TIFF и GUI profiling

A-CONSOLE-INTEGRATION-02 принят scoped: [review](docs/audits/console-integration-02-review-2026-10-10/coordinator-review.md), handoff d47d9563775bd1ecc4d1447292a8837ec40fb067. Координатор не повторял Windows runtime; external gates и152 existing warnings сохранены.

- А ASSIGNED **A-NATIVE-LIBTIFF-01**, ветка **codex/agent-a-native-libtiff-2026-10-10**, [задание](docs/tasks/agent-a-native-libtiff-01-2026-10-10.md). Альтернативный C libtiff внутри existing worker, MSBuild DocViewTiffBackend=Managed|Native, default Managed.
- Б ASSIGNED **B-GUI-PROFILING-01**, ветка **codex/agent-b-gui-profiling-2026-10-10**, [задание](docs/tasks/agent-b-gui-profiling-01-2026-10-10.md). Большой actual-GUI profiling scenario, baseline сейчас, сравнение двух pinned packages от одного source после handoff А.
- [Контракт](docs/contracts/tiff-backend-benchmark-v1.md) и [ownership40](docs/tasks/tiff-profiling-ownership-2026-10-10.json) выше всех исторических ACTIVE/WAIT/ownership ниже. А владеет product/build/минимальными instrumentation changes; Б новыми profiler roots, без src/shared-file edits.
- Пользователь22:19 уточнил: **документ119 синтетический на стенде**. Использовать его реальный привязанный TIFF в GUI, не подменять1000-page metadata mock. Existing rows/files сохранить.
- Профилирование/targeted benchmark/soak теперь явно разрешены текущим поручением; прежнее scoped no-benchmark не блокирует этот пакет. Finite own-process supervisor/no shared stand lock сохраняются. No new default cache/GPU/codec changes без измерений и отдельного решения.
- --console остаётся GUI+observer; SingleInstance SID+session+product, без backend/deployment suffix. File/console политики прежние. Факсы paused, но TIFF G3/G4 codec tests допустимы. Protected host/legacy/submodules/main/tags/schemaOFF/SQL patterns/ADR0007 сохраняются.
- Ordinary commit/push только своей новой ветки. Чужие ветки/integration read-only для агентов; no force/reset/clean/rebase. Публикация заданий не запускает внешние процессы автоматически.

---

## История назначений: revision40 выше имеет приоритет

# Текущий порядок revision39 — компонентный merge выполнен

Продуктовый merge **4a4c73ca3ee0bc929a8a8fc46246e0438dde7207** опубликован в codex/docview-rewrite по последнему поручению пользователя. Это объединённая рабочая база; combined Windows build/runtime и полная интеграция консоли ещё требуют проверки.

А: **A-CONSOLE-INTEGRATION-02**, новая ветка **codex/agent-a-console-integration-2026-10-10**, [задание](docs/tasks/agent-a-console-integration-02-2026-10-10.md). А — единственный исполнитель причинно необходимых startup/SQL/operation/shared-UI интеграционных изменений, включая узкие исправления переданных Б console/logging APIs. Б: **WAIT_A_CONSOLE_INTEGRATION_02**, без параллельных правок. Старые ACTIVE/merge hold/ownership38 назначения ниже исторические; revision39 имеет приоритет только для текущего задания.

Public **--console = обычный GUI + наблюдающая консоль**. Только private observer route работает без GUI. SingleInstance и focus/restore обязательны. Факсы остаются на паузе. Остальные product/data/protected-file границы и действующая console-output policy сохраняются. Внешние агенты не запущены этой публикацией; integration/main для агентов read-only, ordinary push только назначенной рабочей ветки.

---

> Область CONSOLE-RAW-01: текущий этап тестирования/отладки приложения, обычная запускаемая пользователем консоль --console, без отдельной тестовой консоли/профиля. Все данные в ней без маскирования. Это не утверждение постоянного снятия защиты в будущем production release; file/export/email policy прежняя. Формулировки ниже применяются в этой границе.

## Приоритет пользователя 10.10.2026 15:08 МСК — CONSOLE-RAW-01

**Обычная консоль --console выводит все данные без какого-либо маскирования секретов**, во всех пяти пресетах и detail/configuration/error views: исходный SQL и значения параметров, credentials/пароли/токены/cookies/полные строки подключения. [Точное правило](docs/features/console-output-policy.md) выше старых «credentials всегда скрыты» именно для обычной консоли. Нет отдельной тестовой консоли или профиля: обычный --console выводит исходные данные; не требовать отдельный reveal/approval для поля. А сохраняет исходные producer данные для консоли, Б разделяет raw console и protected file projections до redaction. Файлы/export/email/Git сохраняют прежние ограничения. R2/ownership38/SingleInstance/merge hold/fax pause без изменений.

## Уточнение revision38 от 10.10.2026 14:54 МСК — пятый пресет

Кратко / Обычно / Подробно / Всё дополнить **«Только SQL-команды»**: все выполняемые команды и процедуры, безопасный SQL-текст/имя процедуры, длительность и результат, включая успешные выполнения. [Полное дополнение Б](docs/tasks/agent-b-management-console-2026-10-10.md), [producer hooks А](docs/tasks/agent-a-single-instance-console-integration-2026-10-10.md). Файловый журнал остаётся полным независимо от режима, секреты/значения параметров защищены. Ownership38, R2, SingleInstance, fax pause и merge hold без изменений.

## Действующие дополнения revision38 — 10.10.2026 14:46 МСК

Прямое поручение пользователя: утверждена управляющая консоль; удобная детализация для человека, **полные файловые логи для анализа агентом**; **один основной DocView в сеансе пользователя, повторный запуск активирует существующее окно**.

- Б: [B-MANAGEMENT-CONSOLE-01](docs/tasks/agent-b-management-console-2026-10-10.md) дополнительно к прежнему B-UI-COMPLETE-R2, та же ветка codex/agent-b-legacy-ui-polish-2026-10-10. Консоль/логирование — разрешённый функциональный scope Б, не только styling.
- А: [A-SINGLE-INSTANCE-01](docs/tasks/agent-a-single-instance-console-integration-2026-10-10.md) дополнительно к A-NONFAX-COMPLETE-R2, та же ветка codex/agent-a-logic-completion-2026-10-10. Startup/activation и интеграция консоли/замеров остаются А.
- Обоим обязательно [DOCVIEW-SINGLE-INSTANCE-01](docs/features/single-instance-requirements.md). Production identity SID+SessionId+стабильный product, без deploymentRoot. --console/internal workers — отдельные вспомогательные процессы, не вторые основные экземпляры. Независимые synthetic runner namespaces и отсутствие stand lock сохраняются.
- **Экранные пресеты/фильтры/пауза НЕ уменьшают файл:** безопасные structured Trace..Critical; каждое реальное SQL failure в файл, 30s throttle только уведомлений/человеческого вывода. Это заменяет прежний Information-default/category cut/SQL throttle для файла. Credentials/content protections, <=3 days retention и bounded lifecycle сохраняются; реальные потери видимы.
- Только explicit Save в консольном редакторе может менять выбранный HKCU DS key. Обычный startup/preflight read-only, registry-first приоритет прежний; никаких авто-probes DS_buh, горячей смены БД или agent writes в реальные настройки.
- [Ownership revision38](docs/tasks/non-fax-completion-r2-ownership-2026-10-10.json) передаёт Б logging roots/tests и новые ManagementConsole roots; Program/CLI/launch IPC/business producers/DataAccess resolver остаются А. Один physical file — один owner. Уже начатую локальную правку передаваемого файла сохранить и сообщить координатору, не затирать и не вести два варианта.
- R2 work не отменено; прежняя команда остановиться после одного R2 отчёта не отменяет эти addenda. Pinned narrow handoffs через координатора, без merge веток. Полный console entrypoint PASS требует actual assembled proof, не только harness.
- **Merge hold остаётся**, integration product frozen; новые задачи не разрешают merge/main/чужую ветку. Факсы по-прежнему paused, кроме минимального доказанного non-fax blocker у А. Никаких force/reset/clean/rebase, изменений protected/legacy/submodules/tags или чужих процессов. Публикация заданий не означает запуск внешних агентов.

Ниже revision37 и история; при конфликте текущие дополнения revision38 выше.

---

## Текущее назначение — revision37: закончить свои ветки, merge остановлен

**MERGE-ONLY-09 ОТМЕНЁН по указанию пользователя 10.10.2026 14:12 МСК.** Временное разрешение А на integration push отозвано. Б не WAIT.
- **А ACTIVE A-NONFAX-COMPLETE-R2**, только **codex/agent-a-logic-completion-2026-10-10**: [новое задание](docs/tasks/agent-a-non-fax-completion-r2-2026-10-10.md).
- **Б ACTIVE B-UI-COMPLETE-R2**, только **codex/agent-b-legacy-ui-polish-2026-10-10**: [новое задание](docs/tasks/agent-b-ui-completion-r2-2026-10-10.md).

[Общий план](docs/tasks/non-fax-completion-r2-plan-2026-10-10.md) и [ownership37](docs/tasks/non-fax-completion-r2-ownership-2026-10-10.json) обязательны. Закончить прежние code/UI остатки и review findings в собственных ветках. А теперь сам подключает7готовых menu/selection patches и исправляет editor-main Escape/demo seam; Б сам исправляет H02 в своих dialogs, H03 web close и H01 print chooser.

Переданы отБ кА пять файлов: MainWindow.Layout; DocumentEditorSurface.cs/.Menus; DocumentEditorWindow; DocumentSaveStandWindow. NativeElectronicFormPrintDesktop.cs передан отА кБ целиком. Их исходные blobs одинаковы в обеих ветках. Один физический файл — один владелец; нельзя снова оставлять завершённый scope только в unapplied patches.

**Факсы не трогать, если не мешают non-fax работе.** При доказанном blocker только А делает минимальную изоляцию/guard/dependency fix с reproducer, без fax development/recipient wiring/send/UI/targeted suite. C08-I1 отложен.

Уже опубликованный460b4ac остаётся в истории, но frozen/unaccepted и не является базой этих задач. Integration product не менять, новый merge/merge-проверку не выполнять. Main не затронут. Если начал прежнюю проверку — закончить только owned cleanup, сохранить работу/diagnostics и безопасно вернуться в свою ветку. Не reset/clean/force/rebase/cherry-pick всего integration/merge moving sibling.

Protected/local/untracked/experiments сохранить; legacy/submodules/tags/main read-only. SQL patterns/cache/schemaOFF, independent DS registry-first/no DS_buh, common diagnostics, finite own-process/no shared lock и прежние ADR0007/HTML/domain/device/publication границы действуют. Процессы автоматически не запускались. Старые ACTIVE/WAIT/merge-only/ownership35–36 ниже исторические.

---

## История — при конфликте действует revision37 выше

## Текущее назначение — revision36, MERGE-ONLY-09

**А ACTIVE MERGE-ONLY-09 в codex/docview-rewrite; Б WAIT_MERGE_ONLY_09.**
[Задание А](docs/tasks/agent-a-merge-only-09-validation-2026-10-10.md), [coordinator review](docs/audits/merge-09-2026-10-10/coordinator-review.md).
Product merge **460b4ac12fec98a6f0fc8cff0b7ee1e1ec4c323d**, tree **3e392fcabbaba434f08eb3dc5f3e79bfb41d4f02**. Оба scoped handoff объединены; full non-fax/UI completion НЕ принят.

А временно разрешены ordinary commit/push integration только для причинно доказанных merge corrections, необходимых affected checks и собственного отчёта. Право заканчивается с handoff. Б прежнюю UI-задачу не продолжает. Unapplied A/B proposals, H02/H03 старые дефекты, remainder/stamp/imageless scanner и новый функционал не реализовывать в этой проверке. Их точный backlog сохранён в review.

Факсы полностью USER_DEFERRED_FAX_UNTIL_NON_FAX_COMPLETE, включая C08-I1/Program wiring/UI/targeted tests. Preserve protected/local/untracked/experiments, main/legacy/submodules/tags read-only, no force/reset/clean/rebase. Schema/cache OFF, original SQL, independent registry-first DS/no DS_buh probes, common diagnostics, finite owned-process cleanup и прежние ADR0007/HTML/domain/device/publication gates сохраняются. Общего stand lock нет. Координатор Windows/GUI не запускал, процессы агентов автоматически не стартовали.

Все старые ACTIVE09/future parallel/ownership35 ниже исторические на время merge-проверки. Один исполнитель объединённой validation — А.

---

## История — при конфликте действует revision36 выше

## Текущее назначение — revision35, нефаксовая логика и legacy UI

**А ASSIGNED A-LOGIC-COMPLETION-09**, только **codex/agent-a-logic-completion-2026-10-10**: [задание](docs/tasks/agent-a-logic-completion-2026-10-10.md).
**Б ASSIGNED B-LEGACY-UI-POLISH-09**, только **codex/agent-b-legacy-ui-polish-2026-10-10**: [задание](docs/tasks/agent-b-legacy-ui-polish-2026-10-10.md).

MERGE-ONLY-08 [принят scoped](docs/audits/merge-only-08-2026-10-10/coordinator-acceptance.md):0 merge defects, product b35ed189 неизменён,43 unit tests по отчёту А. Общая база новых веток **ecb5ffbf9990fbf7b1323de16eba82822ac825bb**. Процессы автоматически не запускались.

**ФАКСЫ ПОЛНОСТЬЮ ОТЛОЖЕНЫ по последнему указанию пользователя до готовности остального.** C08-I1/Program wiring и все прежние fax tasks не продолжать; existing code сохранять. Нет fax UI polish/localization/new tests/targeted proofs.

[Общий план](docs/tasks/non-fax-logic-ui-plan-2026-10-10.md) и [exact ownership35](docs/tasks/non-fax-logic-ui-ownership-2026-10-10.json) заменяют всё несовместимое прежнее владение. А владеет всей non-fax logic/native/backend/composition; Б147 явными visual paths и своими roots. Один физический файл — один владелец; никаких конкурентных правок членов одного класса. Для чужих файлов exact handoff/patch, затем продолжить независимое. Общие state/CSV/DIV/ADR/task/start — координатор.

Обычные commits/push только своей новой ветки. Временное MERGE-ONLY integration разрешение А закончено. Все старые ACTIVE/WAIT/будущий fax wiring ниже исторические и не возобновляются. Preserve local/untracked/experiments/protected DocumentEditingHostService.cs; main/legacy/submodules/tags read-only. No force/reset/clean/rebase. SQL patterns, schema/cache OFF, independent DS registry-first/no DS_buh probes, common logs/SQL notifications, finite own-process cleanup и прежние ADR0007/HTML/domain/device/publication gates сохраняются. Координатор Windows не запускал и production acceptance не объявлял.

---

## История — при конфликте действует revision35 выше

## Текущее назначение — revision34, MERGE-ONLY-08

**А ACTIVE MERGE-ONLY-08 в codex/docview-rewrite; Б WAIT_MERGE_ONLY_08.** [Задание](docs/tasks/agent-a-merge-only-08-validation-2026-10-10.md), [приёмка/merge](docs/audits/merge-08-2026-10-10/coordinator-review.md).
Product merge **b35ed189fd7991d36eb6283d4ec27cf24937a6b3**, tree **69eea89de73665b3d4cbab7b4b806f5146832060**. C08-R1/C08-I2 закрыты scoped, оба пакета объединены. Runtime merged acceptance ещё впереди.

А разрешены ordinary commit/push integration только для causal merge corrections, необходимых affected checks и собственного отчёта. Право заканчивается с handoff. C08-I1 main fax wiring и иной функциональный backlog не реализовывать в этой проверке. Б прежние задачи не продолжает. Старые ACTIVE08/R1 ниже исторические.

Сохранить local/untracked/protected/experiments; безопасный switch, worktree только при необходимости, no force/reset/clean/rebase. Main/legacy/submodules/tags/protected host read-only. Cache OFF/schema OFF, original SQL patterns, independent DS registry-first, common diagnostics, finite own process supervision и USER_DEFERRED прежние. Windows-прогоны координатор не запускал; процессы агентов автоматически не стартовали.

---

## История — при конфликте действует revision34 выше

## Текущее назначение — review revision33, исправления пакета08

[Проверка](docs/audits/parallel-08-review-2026-10-10/coordinator-review.md): один C08-R1/P1 блокирует merge. Слияние08 НЕ выполнено; прежний принятый product bd56399 не менялся.
- А ACTIVE **A-DESKTOP-08-R1**, только codex/agent-a-desktop-integration-2026-10-10: [задание](docs/tasks/agent-a-desktop-r1-2026-10-10.md), импорт pinned EN/ET captions в свой каталог и план дальнейшего wiring.
- Б ACTIVE **B-COPY-08-R1**, только codex/agent-b-native-contracts-fax-2026-10-10: [задание](docs/tasks/agent-b-copy-capture-r1-2026-10-10.md), exact copy snapshot до await и stale regression.

Большие пакеты08 уже отчитаны — не повторять. Владение32 сохраняется; общий state/AGENTS только координатор. Moving refs не импортировать. NativeFax Program wiring — отдельная функциональная работа ПОСЛЕ объединения и узкой merge-проверки, не часть этих corrections. Реальные endpoints/devices/domain/RC и ADR0007 gates не меняются. Ordinary push только своей ветки, без force/reset/clean/rebase и изменений protected/local/untracked/legacy/submodules. Процессы агентов автоматически не запускались.

---

## История — при конфликте действует revision33 выше

## Текущее назначение — revision32, независимые восьмичасовые пакеты

**А ACTIVE A-DESKTOP-INTEGRATION-08**, только **codex/agent-a-desktop-integration-2026-10-10** — [задание](docs/tasks/agent-a-desktop-integration-8h-2026-10-10.md).
**Б ACTIVE B-NATIVE-CONTRACTS-FAX-08**, только **codex/agent-b-native-contracts-fax-2026-10-10** — [задание](docs/tasks/agent-b-native-contracts-fax-8h-2026-10-10.md).

MERGE-ONLY-07 принят scoped,0 merge defects; право А писать product в integration завершено. Принятый product **bd56399b5ae19471bdf5305dbc56835c324471af**, tree **1330ba39e53aeb03f045665851c1f13ae5ec00ed**. Общая исходная база новых веток **b076a98120c8fceefc8ef4b8b77185e30634d799**, tree **86b10b9a0acfb4028aaff5880d397a0b9fb5715c** (отчёт и отдельная обёртка проверки, product не менялся).
[Приёмка](docs/audits/merge-only-2026-10-10/coordinator-acceptance.md), [исключительное владение](docs/tasks/parallel-completion-8h-plan-2026-10-10.md) обязательны. Все прежние PREPARED/WAIT/MERGE-ONLY и несовместимое старое владение ниже исторические.

А — Program/shared MainWindow/DocumentWindow/shell/menu/print composition/recovery entry/signatures/settings. Б — native save/mutations/renderer/fax recipients и own UI; shared composition у А. Нет конкурентных правок и moving imports; additive ports и exact handoffs.8часов основного объёма +2–3ч резерва, без ожидания между блоками, без фиктивного растягивания.

Сохранить local/untracked/protected файлы; безопасно перейти в свою новую ветку (отдельный worktree только если необходимо). Ordinary push только туда. No reset/clean/force/rebase; main/integration/legacy/submodules/tags/protected DocumentEditingHostService.cs read-only. Independent DS registry-first, SQL patterns/cache OFF/schema OFF, readable logs/date/run/<=3дня/SQL30s/secrets и USER_DEFERRED сохраняются. Finite own-process supervision без общего stand lock. Координатор Windows не запускал; полная production/B20 приёмка не заявлена.

---

## История назначений — при конфликте действует revision32 выше

## Подготовлены следующие пакеты — 10.10.2026 00:16 МСК, НЕ АКТИВНЫ

По просьбе пользователя подготовлены [два пакета примерно на8часов с резервом и раздельным владением](docs/tasks/parallel-completion-8h-plan-2026-10-10.md): А A-DESKTOP-INTEGRATION-08, Б B-NATIVE-CONTRACTS-FAX-08. Это **не новое текущее назначение**: А продолжает только MERGE-ONLY-07, Б WAIT_MERGE_ONLY_07. Будущие ветки ещё не созданы; activation и ownership32 — только после coordinator review PASS. Новые функциональные пункты в integration не выполнять. Подробные файлы задач и критерии в плане.

## Текущее назначение — revision 31, 10.10.2026: merge и только его проверка

**А ACTIVE MERGE-ONLY-07 в codex/docview-rewrite; Б WAIT_MERGE_ONLY_07.** Пользователь подтвердил merge -> проверка -> новые функциональные ветки после PASS. Product merge **bd56399b5ae19471bdf5305dbc56835c324471af**, tree **1330ba39e53aeb03f045665851c1f13ae5ec00ed**; оба handoff сохранены. [Проверка](docs/tasks/agent-a-merge-only-validation-2026-10-10.md), [source review](docs/audits/merge-2026-10-10/coordinator-review.md).

А разрешён обычный commit/push в integration только для причинно доказанных merge corrections, необходимых affected checks и отчёта. Это временное исключение из прежних запретов ниже; завершается с handoff MERGE-ONLY-07. Незавершённые menu/factory/settings bindings, conditional overwrite/ADR0007 и renderer/domain/package gates не исправлять в этой проверке. Б не продолжает прежний пакет. Старые ACTIVE revision30 и старые agent ветки — исторические.

Сначала сохранить local/untracked/experiments и protected DocumentEditingHostService.cs; при необходимости отдельный worktree. Без reset/clean/force/rebase, main/legacy/submodules/tags не менять. Schema/column checks OFF/cache OFF, SQL patterns, independent DS registry-first, читаемые date/run logs <=3дня и SQL throttle30s, secrets protection и USER_DEFERRED сохраняются. Независимые finite own-process invocations, никаких shared stand locks/чужого cleanup. Координатор не запускал Windows; точная объединённая runtime-проверка ещё впереди.

## Текущее назначение — revision 30, независимые пакеты после PASS_MERGE_ONLY

MERGE-ONLY-06 завершён и принят; право А писать merge corrections в integration окончено. Отозванное A-POST-MERGE-06 не возобновлять. Ниже все прежние ACTIVE/WAIT/PLANNED и shared ownership исторические, если противоречат этой revision.

- **А ACTIVE A-RUNTIME-SETTINGS-07**, только **codex/agent-a-runtime-settings-2026-10-09**: [полное задание](docs/tasks/agent-a-runtime-settings-completion-2026-10-09.md).
- **Б ACTIVE B-NATIVE-FORMS-07**, только **codex/agent-b-native-save-forms-2026-10-09**: [полное задание](docs/tasks/agent-b-native-save-forms-completion-2026-10-09.md).

Принятый product: **d67a844b023218a6bd9d3d7fd74603d61facc746**, tree **03bedd15f022cb20de4cea73b64061bd11fa49fb**. Исходный merge **5109c92cdec23a9255cfcdff52d11a9982e2ff27**, tree **aa89a12832c90609378ca56a74c052a448d6790c** принят как PASS_MERGE_ONLY, remaining_merge_defects=0. Общая база создания обеих веток/current integration до активации: **c9216346cbc3eadf10dcf9668b7d5bcf858753ff**, tree **7d536f6a89fd9115121acabd70deded137ace9d9** (добавлены отчёт и isolated proof, product после d67a844 не менялся).

[Приёмка](docs/audits/merge-only-2026-10-09/coordinator-acceptance.md), [исключительное владение](docs/tasks/post-merge-parallel-plan-2026-10-09.md) обязательны. А — Program/shared startup, DataAccess/SQL/logs/splash/preferences/non-Work/UI/IPC/R09. Б — native DocumentSave/ArchiveMutations/ElectronicForms/post-save/print producer, MainWindow.ElectronicForms.cs/Features.cs/FeatureEntryPoints.cs/DocumentWindow.Actions.cs. Каждый завершает большой независимый пакет, без промежуточного ожидания другого; shared contracts additive через exact handoff координатору. Moving refs не импортировать. Общие CSV/DIV/AGENTS/state/ownership ведёт координатор, исполнители подают раздельные proposals.

Сначала сохранить local/untracked/experiments и protected DocumentEditingHostService.cs; при необходимости отдельный worktree от новой ветки. Обычный push только своей новой ветки. Старые refs сохранены; main/integration/submodules/tags не менять. No force/reset/clean/rebase. SQL server-visible patterns, cache OFF/schema-column checks OFF, secrets protection и USER_DEFERRED публикация/домен/реальные endpoints сохраняются. Нет общей блокировки даже одного RDP; unique invocation и finite cleanup только своих PID/starttime/session/descendants. Проверки агента приняты по отчёту и source review; координатор Windows/WPF не запускал, production acceptance не заявляет.

## Приоритет пользователя 09.10.2026 19:49 МСК — revision 29, только merge corrections

**Отменено широкое A-POST-MERGE-06 и его единое владение всем backlog.** Сейчас А получает [MERGE-ONLY-06](docs/tasks/agent-a-merge-only-validation-2026-10-09.md) **в codex/docview-rewrite**: проверить объединённую версию и исправить только причинно подтверждённые ошибки merge. Это узкое прямое разрешение А на обычный commit/push в integration; оно выше прежнего запрета ниже и заканчивается после merge-only handoff. Main/submodules/старые agent ветки не менять. Б WAIT_MERGE_ONLY.

M09E-01–07 и 10 PARTIAL BGA — прежние gaps/validation/documentation, а не доказанные merge regressions. В integration их не реализовывать. При отсутствии/устранении merge defects и PASS_MERGE_ONLY координатор без нового согласования создаёт две новые ветки с большими непересекающимися пакетами по [плану](docs/tasks/post-merge-parallel-plan-2026-10-09.md). Пока ветки PLANNED и эти пакеты не активны.

А runtime/settings, Б native save/forms — только будущее распределение. Shared файлы имеют одного владельца; handoffs additive, общие реестры через раздельные proposals. Работу не раздувать тестовыми повторами и ожиданием другой ветки. Подробные границы и критерии в заданиях. Protected user file/local/untracked, cache OFF/schema OFF, SQL patterns, USER_DEFERRED и independent own cleanup сохраняются. Предыдущие назначения ниже исторические.

## Текущее назначение — 09.10.2026, вечерний merge, revision 28

**А: READY_TO_RESUME, A-POST-MERGE-06. Б: STOPPED_BY_USER.** Пользователь остановил обоих агентов; затем поручил merge, проверку и подготовку исправлений А. Product merge **5109c92cdec23a9255cfcdff52d11a9982e2ff27** опубликован с сохранением обеих историй. [Проверка MERGE-VAL-06](docs/audits/merge-2026-10-09-evening/coordinator-review.md): SOURCE_REVIEW_CHANGES_REQUESTED, объединённая runtime проверка ещё не выполнена.

[Новое задание А](docs/tasks/agent-a-post-merge-corrections-2026-10-09.md) и ownership revision 28 выше всех исторических ACTIVE/WAIT/владельцев ниже. А после возобновления единолично исправляет DB roles/SQL diagnostics/startup splash/shared composition, post-save forms/settings и перечисленный BGA backlog. Прежний shared scope Б передан А в пределах этого задания. Б остаётся остановлен, новых изменений не начинает. Координатор агентов не запускал.

Рабочие ветки сохраняются; integration и обе agent branches синхронизируются fast-forward с объединённой версией и заданиями. А пишет только в свою текущую ветку. Перед обновлением сохранить local/untracked и protected user file; при конфликте использовать отдельный worktree, без reset/clean/force. Legacy/submodules, server-visible DB patterns, cache OFF, schema/column checks OFF и USER_DEFERRED endpoints/publication сохраняются. Нет общей блокировки стенда. Старые отчёты являются evidence своих SHA, не приёмкой нового merge.

## Требование пользователя 09.10.2026 18:09 МСК — STARTUP-SPLASH-01

**Сразу при старте DocView показать исходную картинку Архива из legacy; после готовности главного окна сразу скрыть/освободить.** Источник: Forms/SplashForm.resx → cabinet.Image, подпись «Архив документов». [Полный контракт](docs/features/startup-splash-requirements.md): первая отрисовка до длительной инициализации/SQL, без фиксированного sleep, cleanup при ready/error/cancel, SQL-уведомления не перекрывать.

Ownership 27: А — новый WPF presenter/resources/поставка; Б — shared Program/MainWindow lifecycle/IPC wiring. Не переносить WinForms/DoEvents, не менять legacy. Предыдущие DB-CONNECTIONS-SOURCE-02 и LOG-SQL-NOTIFY-01 полностью сохраняются. Применить в текущих заданиях и подтвердить в следующем handoff; предыдущие назначения ниже уточнены этим требованием.

## Требование пользователя09.10.2026 17:55 МСК — DB-CONNECTIONS-SOURCE-02

Строку подключения **каждой БД** получать сначала из одноимённого значения `HKEY_CURRENT_USER\SOFTWARE\Kesco`; если раздел/значение отсутствует — из переменной окружения с тем же legacy именем: DS_user/DS_doc/DS_person/DS_buh. Registry выше environment, выбор независим для каждого ключа. Нет silent fallback на другое подключение; invalid/access denied не считать отсутствием.

[Полный контракт](docs/database-connection-requirements.md). А — единый registry/env resolver и preflight; Б — потребители результата, без второго resolver. Только чтение под текущим пользователем; реальные значения/credentials не публиковать. Текущие задания и ownership26 сохраняются; эту поправку применить в коде/templates/tests и подтвердить в следующем отчёте. Прежние неоднозначные runtime config rules ниже уточнены этим порядком.

## Обязательное требование пользователя09.10.2026 17:43 МСК — LOG-SQL-NOTIFY-01

[Полный контракт логов/SQL-уведомлений](docs/logging-sql-notification-requirements.md) имеет приоритет над историческими privacy/retention/file-layout правилами ниже. **Logging.DisableAnonymization=true** по умолчанию — читаемые диагностические данные без анонимизации; false возвращает redaction. Защита authentication secrets сохраняется. **Retention максимум3дня**, разделение **по дате и каждому запуску**, не общий файл всех экземпляров.

**SqlErrors.ShowNotifications=true** по умолчанию: закрываемое немодальное SQL connection/execution/timeout уведомление. Session-only cache, одинаковая ошибка не чаще1показа и1log-event за30секунд; первая сразу, dismiss не сбрасываетcooldown, повтор только при новом поступлении ошибки. ФлагUIoff не отключает log.

Ownership26: А common logging/config/rotation/redaction/session admission+UI presenter; Б DataAccess SQL error publication/DBrole и shared composition, без второгоlogger/throttler. Database factories по прежнему уА. Оба применяют в текущих заданиях и отражают в следующем handoff. Ранее14дней, shared:true файл и безусловная анонимизация больше не являются требованиями. Остальные ограничения DB/schema/cache/externaleffects сохраняются.

## Обязательное требование пользователя09.10.2026 17:23 МСК — DB-CONNECTIONS-LEGACY-01

**Каждой БД — своя независимо заданная строка подключения. Имена параметров строго как в legacy: DS_user, DS_doc, DS_person, DS_buh.** Никакой общей строки с подменой catalog, fallback на DS_doc/localhost или новых имён вместо legacy. Для дополнительных БД сначала подтвердить имя исходниками; не изобретать ключи. [Полные требования/источники/приёмка](docs/database-connection-requirements.md).

А — конфигурационные ключи, DataAccess factories, templates/preflight/поставка; Б — правильные database-role consumers и shared composition, без дублирования parserА. Это уточнение ownership25 к revision24; текущие задачи продолжаются, прежний новый env/stand контракт подлежит приведению к legacy. DB server-visible patterns/USER_DEFERRED/schema checksOFF/защита секретов сохраняются. В следующем отчёте обоим отметить принятие требования и remaining issues. Ниже исторические указания не отменяют этот приоритет.

## Текущее назначение 09.10.2026 12:21 МСК — revision24

Б закончил [аудит B01–B18](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/e3bfce70ab8c48a91ce42d3784cf5acfb919ba3d/docs/audits/b01-b18-gap-audit-2026-10-09/report.md); [review](docs/audits/b01-b18-gap-review-2026-10-09.md) **ACCEPTED_SCOPED_FOR_REMEDIATION**. **Б ACTIVE B-B01-B18-REMEDIATE-01**, [полное задание](docs/tasks/agent-b-b01-b18-remediation-2026-10-09.md). Прежний read-only audit режим снят для scope исправлений; ветка остаётся codex/agent-b-b01-b18-gap-audit-2026-10-09. Все21 ID закрывать evidence либо конкретным оставшимся gate, не одним общим PASS.

**А продолжает B19–B20/domain preparation**. [Ownership24](docs/tasks/development-ui-ownership.md) передаёт новые functional edits R00/Program/MainWindow/StartupCommandLine и R01–R08 Б; А сохраняет прежние локальные edits и публикует handoff, новые B19 extensions делает отдельно. Не перезаписывать конкурентный код и не merge moving refs. DEP-A19 settings у А; CSV rows A19/20 vs B01–18; новые DIV А148..199, Б200..299. Protected user file/DB patterns/Guard/cacheOFF/schemaOFF/USER_DEFERRED неизменны. Общая блокировка стенда запрещена.

Ниже исторические назначения; эта revision24 выше прежних B audit-only и широкого A shared ownership.

## Текущее назначение 09.10.2026 10:46 МСК — revision23

MERGE-VAL-05 принят как **ACCEPTED_SCOPED**: [review](docs/audits/merge-validation-2026-10-09/coordinator-acceptance.md), финальный report А `aa528f26b9a4281b18533149a00a54c6f2ccb1b4`. Проверенный product `0c9df0a4fbce1d2b2d5b133edc0ca259cd100c40`.

- **А ACTIVE A-B19-B20-DOMAIN-01**, `codex/agent-a-b19-b20-domain-prep-2026-10-09`: [B19–B20 и подготовка запуска в реальном тестовом домене](docs/tasks/agent-a-b19-b20-domain-prep-2026-10-09.md). Реализация, package/preflight/runbook и доступные проверки; B20 не закрывать поверх открытых обязательных gates.
- **Б ACTIVE B-B01-B18-GAP-AUDIT-01**, `codex/agent-b-b01-b18-gap-audit-2026-10-09`: [независимый аудит остатков бизнес-логики и UI B01–B18](docs/tasks/agent-b-b01-b18-gap-audit-2026-10-09.md). Product read-only; доказательные findings/coverage и backlog, без конкурентных исправлений.
- [Ownership revision23](docs/tasks/development-ui-ownership.md) и новые START-HERE выше всех исторических ACTIVE/WAIT/validation-only/старых branch names ниже. Текущий push только в новую собственную ветку. Общая блокировка/очередь стенда полностью отменена: уникальные invocation и owned cleanup. Cache OFF/schema checks OFF/DB patterns и внешние USER_DEFERRED сохраняются.
- Работа продолжается без промежуточных подтверждений; источники и acceptance scope фиксировать честно. Реальный тестовый домен сейчас **подготовить**, не объявлять запущенным без фактического запуска. После B20 отдельный полный UI/performance audit сохраняется.

## Текущее назначение 09.10.2026 — revision22

Merge опубликован: `0c9df0a4fbce1d2b2d5b133edc0ca259cd100c40`, tree `1a48d800df570f753b654fa7ac051e96fd6b88b5`. **А ACTIVE MERGE-VAL-05**, [точное задание](docs/tasks/agent-a-merge-validation-2026-10-09.md); **Б WAIT_VALIDATION**. А проверяет exact source в отдельном worktree, product/Guard read-only, публикует только свой отчёт. Предыдущие задания и указания ACTIVE/очереди стенда ниже исторические; не возобновлять их. Общей блокировки стенда нет. Исходники объединены после scoped review, полный B13–B18/production acceptance не заявлен.

## Merge 09.10.2026 — source packages integrated, exact runtime verification pending

По поручению пользователя объединяются А `0c19c6b6de5d61068dc14c960239f6754238a668` и Б `dbc0dbc79dc2434c1792a7b3985a2d1b1e75249a` в `codex/docview-rewrite`. [Scoped review](docs/audits/merge-2026-10-09/coordinator-review.md). Source/report review не выявил новых блокирующих ошибок; полный B13–B18/production статус не закрыт. **Предыдущие A-UI-UNIFY-02/B-COMPLETE задания завершены доступным handoff; новые product правки до review/назначения не начинать.** А получает MERGE-VAL-05 exact объединённого commit отдельным pinned task; Б ожидает результат, стенд никому не блокирует. Source/Guard read-only при validation. Merge сохранил A визуал и B MailHistory cleanup callback. UI-THUMB-EMPTY уже есть в B b06092a; предыдущий А OPEN исторический. Последние независимые invocation/owned cleanup, cache OFF/schema checks OFF и USER_DEFERRED внешние endpoints сохраняются. Исторические назначения ниже не являются текущими.

## Координация 08.10.2026 22:05 МСК — А продолжает A-UI-UNIFY-02

По поручению пользователя А получил [следующий самостоятельный пакет](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/90ba359a8df0259b4a15d8efe745fb41a4d95438/docs/tasks/agent-a-ui-unification-followup-2026-10-08.md): runtime-проверка39 source-only файлов из прежнего57-file whitelist, клавиатура/доступные подписи/UIA, исправление реальных визуальных дефектов, native DPI только в доступном собственном контексте. Ownership revision21 сохраняет границы ниже. А может править только presentation metadata/визуал в прежних views и свои helpers/probe; функциональные constructors/callbacks/handlers, в том числе добавленный Б MailHistory cleanup, не передаются А. Б продолжает своё текущее задание, не ждёт этот пакет; UI-THUMB-EMPTY остаётся в scope Б. Финальный А961f930 прошёл production source review для продолжения, но UI пакет ещё не получил окончательную runtime/визуальную приёмку координатора. Не merge движущийся A ref; текущий functional A pin остаётся f7dd2b0. Новых общих блокировок/изменений стенда нет.

## Координация 08.10.2026 20:14 МСК — А получил визуальную унификацию

По поручению пользователя А выполняет **A-UI-UNIFY-01** в прежней A completion ветке: [точное задание](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/533e5b7303dddcbe65c7aeb7bc13c9c7f45361d6/docs/tasks/agent-a-ui-unification-2026-10-08.md), [ownership revision20](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/533e5b7303dddcbe65c7aeb7bc13c9c7f45361d6/docs/tasks/development-ui-ownership.md), [57 зарезервированных views](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/533e5b7303dddcbe65c7aeb7bc13c9c7f45361d6/docs/tasks/ui-unification-a-whitelist-2026-10-08.json). Эти ссылки каноничны для нового назначения А и выше прежних ACTIVE A-COMPLETE-1518/WAIT и старого state в этой ветке. Б продолжает своё текущее задание без ожидания визуального пакета; его функциональный scope/shared files сохранены. А не меняет Program/MainWindow, save/output/editor, shared Controls/config/csproj/Guard/registry/DIV и функциональную логику. Не делать параллельные визуальные правки 57 views из whitelist; необходимое функциональное пересечение отметить для согласования отдельно.

Для текущей B13–B18 интеграции финальный А фиксирован: `f7dd2b059a8e73c9fddd56f1fa962d9ab41deea6` (уже включён в merge089e100). **Не merge движущийся A ref**: новый визуальный пакет принимается/объединяется отдельно после review. Эта новая задача не является условием завершения текущего функционального отчёта Б. Общая блокировка стенда не возвращается; действуют последние пользовательские правила независимых запусков ниже. Остальные ограничения и текущее назначение Б без изменений.

## Приоритет пользователя 08.10.2026 — независимые запуски без общей блокировки

По прямому указанию пользователя общая блокировка агентов отменена полностью, включая один Windows/RDP-сеанс. Не ждать передачи стенда/STAND_RELEASED другого агента; пятиминутный опрос освобождения больше не нужен. Mutex обёртки имеет уникальное имя на каждый запуск и не координирует агентов. Guard проверяет только собственные PID/starttime/SessionId и их потомков, конечный supervisor и фактическое завершение/cleanup. Чужие процессы и недоступная чужая CommandLine не блокируют запуск. Не завершать чужие процессы. Прежние указания о глобальной последовательности и неизменности Guard438ee53 заменены только в этой части. SQL/schema/privacy и запрет cleanup чужих файлов остаются. Файловые/SQL сценарии используют свои fixture targets; наличие параллельной работы не доказывает неизменность общих счётчиков.

# DocView — постоянные правила агента

## Приоритет пользователя 08.10.2026 — полностью локальный guard

Общий межсеансовый слот А/Б отменён прямым указанием пользователя. Каждый агент независимо выполняет сборки, тесты, GUI и диагностику в своём checkout/RDP-сеансе под `Local\DocView.AgentAB.StandLease`. Ожидание передачи `STAND_RELEASED` другим агентом не требуется. Чужие SessionId исключаются до классификации runner/проверки CommandLine; недоступная CommandLine своего сеанса по-прежнему означает отказ. Каждый прогон владеет своими процессами, TEMP/evidence и синтетическими данными; чужие процессы/данные не очищать. После прогона явно освобождать свой guard в finally и подтверждать завершение своих процессов. Сообщение об освобождении относится только к своему сеансу, не блокирует другой. Это заменяет все требования общей очереди/Б первым/межсеансовой передачи ниже; ownership исходников и прочие ограничения сохраняются.

## Активное назначение 08.10.2026 — completion B13–B18

**А ACTIVE A-COMPLETE-1518** в `codex/agent-a-b15-b18-completion-2026-10-08`; **Б ACTIVE B-COMPLETE-1314** в `codex/agent-b-b13-b14-completion-2026-10-08`. MERGE-VAL-04 принят как SUCCESS_SCOPED по source/report review; product `614c811`, report А `d2ae453`. Native/production acceptance не следует из этого результата. [Текущий порядок/приёмка/ownership revision19](docs/tasks/post-validation-b13-b18-rotation-2026-10-08.md), [А](docs/tasks/agent-a-b15-b18-completion-2026-10-08.md), [Б](docs/tasks/agent-b-b13-b14-completion-2026-10-08.md) приоритетны над всеми историческими WAIT/validation-only/старыми ветками ниже.

Общая source/docs база `832a782fad2603dc630c58248a2b74afca669b0f`; обе новые ветки получают одинаковый coordinator task commit поверх неё. Один большой пакет каждому без остановок после подпунктов. Б — native B13/B14/shared/artifact/registry/DIV; А — B15–B18 consumer roots, включая возвращённые Delivery/Acquisition. Б локально merge exact final published **новый** A SHA и подключает shared UI/ports; integration/main — координатор. Ordinary push исполнителя только своей новой ветки. Старые refs сохраняются, local/untracked/user files не трогать.

Installed master/WSC/Kesco_XP подтверждены; Б обязан подключить исходный native SQL/master save, **без simulator в production save flow**. Simulator только explicit demo/tests, не fallback. Server-visible DB patterns, SQL2008R2, no DDL/options/grants/reinstall сохраняются. Прогоны независимы по RDP-сеансам под Local guard; межсеансовая очередь и ожидание STAND_RELEASED отменены последним указанием пользователя. Guard priority438ee53, finite owned-process supervision; cache default OFF/schema checks OFF. Не полный suite/benchmark. Внешние mail/print/fax endpoints и scanner/account mutations требуют конкретного доступа; доступную реализацию закончить, непроверенное не выдавать за завершённый этап.


## Приоритет пользователя 08.10.2026 12:38 МСК — merge и проверка А

**А ACTIVE MERGE-VAL-04; Б WAIT.** Объединённый product source `614c81105544afcc5e0be3f496d1f9fed5e5cac0`, tree `8424a63bb255b9d0f075b7df1c7ddfff763a9b6f`. [Задание А](docs/tasks/agent-a-merge-validation-2026-10-08.md) канонически опубликовано в `codex/docview-rewrite`: проверка только затронутых merge изменений, без полного suite. А тестирует exact source в detached worktree и публикует reports в прежнюю собственную ветку; product/Guard read-only, integration пишет координатор. Это заменяет прежнее назначение post-merge validation Б и все исторические ACTIVE/WAIT/correction batches ниже.

Последний M08-R2-WIRING принят scoped; [review](docs/audits/merge-2026-10-08/coordinator-review.md). [Локальная SQL baseline](docs/tasks/local-master-stand-baseline-2026-10-08.md): master procedures/WSC/Kesco_XP уже установлены по поручению пользователя; прежний blanket missing-master gate устарел. Никакой автоматической переустановки/DDL. Реальный native product save ещё требует подключения и проверки.

После завершённого отчёта А и coordinator review создать новые ветки и completion tasks: Б B13–B14, А B15–B18 по [порядку перехода](docs/tasks/post-validation-b13-b18-rotation-2026-10-08.md). Сейчас новые ветки не создаются и эти пакеты не активны. Ошибки/блокировки из законченного тестирования явно включить в последующие задания, не скрывать. Ownership revision18. Guard438ee53/cache OFF/schema checks OFF, preserve local/untracked/user files, обычный push без force.

## Повторный review 08.10.2026 — B-MERGE-R08-R2-WIRING

**Б ACTIVE B-MERGE-R08-R2-WIRING**, **А WAIT**. Проверен B `8e149a0fe2ab654db2d76d1f3857b3ba6025574b`; M08-R1 и M08-D1 приняты в ограниченной области по source review и pinned evidence Б. **M08-R2 остаётся блокером:** DemoIncomingDesktop передаёт в AcquisitionFeatureFactory себя как IAcquisitionSaveConsumer, но не передаёт RecoveryAuthority/ReconcileWithEvidenceAsync. Исправить реальный desktop wrapper и проверить этот путь по [актуальному дополнению задания](docs/tasks/agent-b-pre-merge-corrections-2026-10-08.md). Это назначение выше прежнего трёхпунктного batch ниже. Не повторять принятые viewport/PDF матрицы без изменения этих исходников. Product merge удержан; новых веток/крупных пакетов нет. Ownership revision17, остальные ограничения сохранены.

## Назначение 08.10.2026 — pre-merge corrections

**Б ACTIVE B-MERGE-R08**, codex/agent-b-b13-b14; **А WAIT**, codex/agent-a-b15-b18. [Review](docs/audits/pre-merge-review-2026-10-08.md) нашёл открытые M08-R1/R2; product merge пока не разрешён результатом проверки. [Задание Б и точный временный whitelist](docs/tasks/agent-b-pre-merge-corrections-2026-10-08.md), [ownership revision16](docs/tasks/development-ui-ownership.md) выше исторических назначений ниже. Аудит А завершён с product failures, не даёт разрешения внедрять performance plan. А стенд не занимает. Б исправляет viewport/recovery и диагностирует bounded PDF failure; новые consumer файлы переданы только для этого seam. После исправлений coordinator review/merge, проверка exact объединённого SHA остаётся у Б. Guard438ee53/cache OFF/schema checks OFF сохраняются; focused checks, без full suite.

## Назначение 07.10.2026 — аудит производительности редактора после приёмки А

A1518-R1/R2/R3 [приняты в ограниченной области](docs/audits/agent-a-b15-b18-review-fixes-acceptance-2026-10-07.md), продуктовый A SHA `2c02b540d599e7bebb695ae05d3bc891da826570`. **А ACTIVE A-IMG-PERF-01** в прежней codex/agent-a-b15-b18: [точное задание](docs/tasks/agent-a-document-image-editor-performance-boost-audit.md), source read-only, новые audit/measurement roots. Это разрешённый пользователем ранний аудит редактора до B20; общий post-B20 аудит сохраняется. Б ACTIVE B13/B14 и интеграция exact принятого A SHA, без ожидания аудита. Существующие product/editor/artifact/worker/Guard/shared файлы остаются у Б. Эти назначения выше прежних WAIT/CHANGES_REQUESTED/A-B15-B18 ACTIVE и исторических ролей ниже. Full-page cache OFF, focused tests, no full suite.

## Назначение пользователя 07.10.2026 20:01 МСК — новые ветки и два задания Б

А ACTIVE A-B15-B18-01 в codex/agent-a-b15-b18. Б ACTIVE MERGE-VAL-03 scoped + B-B13-B14-01 в codex/agent-b-b13-b14. [Порядок и исключительное владение](docs/tasks/parallel-b13-b18-2026-10-07.md) заменяют исторические WAIT/no-rotation/visual-only/full-run указания ниже. Б получает оба задания сразу, объединяет свою локальную validation работу и новый пакет обычным Git merge; после готовности А также локально объединяет его exact опубликованный SHA и публикует только свою новую ветку. Integration/main остаются за координатором. MERGE-VAL-03 проверяет только изменённые последним merge paths/contracts и прямо затронутые сценарии, не полный suite. Б13/B14 и shared roots у Б, B15–B18 новые feature roots у А. А начинает независимую работу сейчас; отсутствие прежней приёмки не выдаётся за SUCCESS. Старые ветки пока сохранить.

## Приоритет пользователя — merge 07.10.2026, проверка у Б

Работа A-IE-01 и MERGE-FIX-B-01 объединена в e83cb9abffdc8103ef4ddd39bf558238281129d5. Guard имеет приоритет точной версии 438ee53; не возвращать cross-session Global lease/старую классификацию. Б выполняет **MERGE-VAL-03**, [точное задание](docs/tasks/post-merge-guard-validation-2026-10-07.md); А ждёт и стенд не занимает. Это заменяет исторические A-validation/отдельный IE merge/active IE поручения ниже. A-IE-01 интегрирован только как controlled POC с BLOCKED real navigation, не как завершённый adapter. После SUCCESS и coordinator review — новые ветки и единые пакеты: Б B13–B14, А B15–B18; до этого их не начинать.

## Текущее поручение пользователя — 07.10.2026 16:49 МСК

Приоритет над всеми историческими назначениями ниже: **А — `codex/agent-a-legacy-ie`, A-IE-01; Б — `codex/agent-b-merge-fixes`, MERGE-FIX-B-01**. [Переход и история](docs/tasks/branch-rotation-legacy-ie-2026-10-07.md). Старые agent refs удаляются по поручению пользователя, push в них запрещён. Новые ветки/IE задание разрешены до закрытия MERGE-VAL-02, но FAILED результат не принят. А не ждёт Б для source work; стенд общий и последовательный, Б приоритетен. Browser temporary opt-in implementation/COM и при необходимости WinForms только в isolated LegacyHost разрешены A-IE-01; это не production activation/engine replacement. Б имеет узкое исключение из visual-only для correction. Новый exact integration после fixes всё равно проверяется по отдельной команде.

## Приоритет 07.10.2026 — MERGE-FIX-B-01

По прямому поручению пользователя исправления FAILED/BLOCKED результата А теперь выполняет **Б** в существующей codex/agent-b-legacy-ui, включая только функциональные lifecycle/validation files, перечисленные в [задании](docs/tasks/agent-b-post-merge-corrections-2026-10-07.md). Это узкое исключение из visual-only роли ниже. **А ждёт Б**, product/tools не меняет и стенд не занимает. Новых веток до итоговой проверки А и coordinator acceptance нет. Актуальные START-HERE/state/ownership имеют приоритет над историческими назначениями ниже.

## Актуальное назначение пользователя — 06.10.2026, после MERGE-VAL-01

Для текущих задач A-DEV-01 и B-UI-01 применяются [новое разделение](docs/tasks/development-ui-ownership.md) и актуальные START-HERE.
А: `codex/agent-a-development` — основная разработка, весь новый функционал и новый UI.
Б: `codex/agent-b-legacy-ui` — только визуал законченных форм по [точному whitelist](docs/tasks/ui-parity-initial-whitelist.json).
Исторические ниже роли «А B00–B13 / Б B14», старые audit branch names и combined hold заменены этим назначением. Обычный push исполнителя разрешён только в свою указанную новую ветку; остальные запреты Git сохраняются. B14 production/browser gates этим не открываются.
Новые/незаконченные окна и функциональные изменения готовых окон — А; Б не меняет поведение. Файлы активного визуального batch зарезервированы за Б до review/возврата координатором.
Визуальная цель — legacy-композиция всех завершённых форм с поимённым учётом отличий; прежние «80%» не заменяют проверку текущего batch. Принятые DIV/безопасность/доступность сохраняются.
Полные задания: [А](docs/tasks/agent-a-main-development.md), [Б](docs/tasks/agent-b-legacy-ui-parity.md). Остальные архитектурные, DB, privacy и testing требования ниже сохраняются.

## Контекст и восстановление работы

- Разработка: `C:\docView_migration\docView`, локальная ветка
  `audit/codex-agent-a-remediation` по поручению пользователя. Текущее задание:
  [Agent A START HERE](docs/codex-prompts/agent-a/00-START-HERE.md), шаги выполнять
  последовательно, после handoff не начинать B14+ без нового задания. Затем следовать
  [порядку публикации и ожидания задания](docs/audits/agent-a-remediation-handoff.md).
  Legacy: `C:\docView_migration\docView_old`, источник
  поведения, без изменений в рамках новой реализации.
- Сначала определить текущий сценарий и незавершённую работу по
  [реестру](docs/migration-progress.csv) и [детальным заданиям B00–B20](docs/migration-agent-plan.md).
  Проверить Git status и последние коммиты; не затирать чужие изменения.
- Выполнять этапы **только по детальным заданиям** и их feature-документам.
  Неполное задание дополнить до реализации. [Общий план](docs/migration-plan.md)
  задаёт порядок, [анализ legacy](docs/legacy-business-analysis.md) — исходные пути.
- Цикл этапа: **вся логика → визуал legacy → автоматические тесты и GUI-сценарии
  симулятора → отладка и проверка → локальный коммит → push в свою audit-ветку → следующий этап**.
  Новые тесты писать после всей логики/визуала этого этапа; существующие регрессии
  и сборки разрешены в процессе. Не откладывать тесты до конца всей миграции.
- Продолжать без остановок после промежуточных коммитов и завершённых этапов.
  Реализация, проверка на стенде и подтверждённая production parity — разные статусы.
  Обновлять реестр и документацию; сборка не доказывает функциональную полноту.
- Два независимых агента ведут собственные ветки по
  актуальным заданиям и непересекающимся границам:
  A — `audit/codex-agent-a-remediation` (B00–B13),
  Б — `audit/codex-agent-b-b14-output` (B14).
  Б продолжает [B14.03: local publisher, hardening и tests](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/audit/codex-agent-b-b14-output/docs/tasks/second-agent-b14-filesystem-hardening-8h.md)
  в своей ветке; отсутствие файла в ветке А не разрешает А начинать B14.
  А не меняет семь roots Б: `src/DocView.Domain/DocumentOutput/`,
  `src/DocView.Application/DocumentOutput/`, `src/DocView.Infrastructure/DocumentOutput/`,
  `tests/DocView.Tests/DocumentOutput/`, `docs/features/document-output-planning/`,
  `docs/features/document-output-disk/`, `docs/features/document-output-filesystem/`.
  Общие файлы, B13, UI/SQL/imaging и финальная интеграция остаются у А;
  изолированный local filesystem adapter и его tests теперь принадлежат Б.
- После B20 выполнить [обязательный план визуального аудита и аудита производительности](docs/audits/post-b20-ui-performance-plan.md).
- Пользователь делегировал решения по **любому DIV**: выбрать рекомендуемый вариант,
  **до изменения поведения** записать источник, решение, последствия и проверку
  в единственный [legacy-divergences.md](docs/legacy-divergences.md). Не выдавать
  решение агента за отдельное подтверждение пользователя. Поведение без DIV сохранять.
- **Паттерны доступа к БД из DocView с точки зрения серверной СУБД не меняются**
  (финальная формулировка пользователя 05.10.2026). DIV допускают расхождения
  бизнес-логики и клиентской реализации в этих границах. В частности, новый клиент
  не пишет в дополнительные поля таблиц, в которые legacy-клиент не писал.
  Сопоставлять назначение и фактические read/write операции, write targets,
  вызовы существующих процедур и серверные side effects, а не только отсутствие
  DDL или одинаковые .NET DTO. Чтение поля не разрешает его запись; server-owned
  audit/default/trigger fields не присваивать клиентом самостоятельно.
  Асинхронные очереди, другой .NET API и оптимизация клиента сами по себе не
  являются изменением серверного паттерна. Они не разрешают новый DB workflow,
  подмену обязательных серверных эффектов, схему/процедуры/triggers или новые
  column writes. Неясный server-visible pattern проверить по legacy до реализации;
  отдельные явные указания пользователя сохраняют приоритет. Новый Application
  API или simulator не являются доказательством совместимости реального SQL пути.
- Последние явные решения пользователя и эти постоянные правила имеют приоритет
  над историческими формулировками справочников. Детали открывать по задаче;
  не загружать все справочные документы для каждого восстановления контекста.

## Неизменные границы

- .NET 10, C#. Текущий UI — WPF, визуальное дерево только в C#, без XAML/WinForms.
  **MVVM**; переносимые ViewModels в Presentation.Core, без WPF/Avalonia API.
  WPF в перспективе заменяется Avalonia; новая общая imaging-логика переносима,
  без GDI+/System.Drawing.Common. Windows-адаптеры изолированы.
- Domain — правила; Application — сценарии/порты; Presentation — состояние/виды;
  Infrastructure — технические адаптеры; Persistence — SQL конкретной СУБД.
  В UI нет SQL, файловой, интеграционной или бизнес-логики. Новая реализация чистая
  и оптимизированная: сохранять поведение, а не избыточную архитектуру legacy.
- ADO.NET + Dapper. Соединения, выполнение запросов и ошибки БД — в отдельной
  DataAccess-сборке. Production SQL совместим с SQL Server 2008 R2; стенд SQL2022
  не доказывает такую совместимость. Слои выше provider допускают PostgreSQL.
- Блокирующие операции асинхронны, отменяемы, с владельцем, наблюдаемыми ошибками
  и конечными timeout. Никаких DoEvents, sync-over-async/UI waits, неограниченных
  фоновых задач. Приоритет — события и ограниченные async-очереди; таймеры только
  для обоснованных исключений. Память, конкуренция, очереди и native workers ограничены.
- Ленивая загрузка визуала и данных везде, где допустима; virtualization/recycling,
  отмена устаревших загрузок и защита от поздних результатов. Тяжёлый TIFF/PDF —
  постранично/тайлами в отдельном worker, с явным владением streams/buffers/handles.
- **Полноразмерный кэш пока отключён по умолчанию** по последнему решению
  пользователя; миниатюры и текущий displayed frame независимы. Не включать его
  автоматически. [Конфиг и контракт](docs/features/document-page-cache.md).
- Текущий визуальный ориентир — примерно 80% сходства с legacy, с сохранением
  расположения основных областей и сценариев. Точная пиксельная копия не обязательна;
  бизнес-семантика, безопасность и отзывчивость не ослабляются.
- Все проекты `src` сгруппированы по функциям. Основной partial-класс и `Type.*.cs`
  держать вместе, например `Application/CatalogBrowser`; новые файлы добавлять в
  соответствующую группу. [Карта исходников](docs/source-layout.md).
- Нет секретов/документного содержимого/лишних персональных данных в Git или логах.
  Единый Microsoft ILogger и стандартная .NET Compliance data classification/redaction;
  типизированные события, default-deny для произвольных данных. SensitiveNames —
  дополнительный фильтр, не основная защита. Не писать raw exception messages,
  SQL/connection strings, tokens, тела документов/писем даже в Debug или email.
- Поддерживать meaningful XML-документацию нетривиальных контрактов/кода: зачем,
  слой/сценарий, владение, side effects, async/cancellation и ограничения.
  Обновлять README/feature docs/DIV вместе с реализацией, без выдуманной parity.

## Полномочия и запреты

- По последнему прямому разрешению пользователя 05.10.2026 исполнители A/Б
  самостоятельно делают commits и **обычный push только в свою audit-ветку**,
  включая финальный handoff, без отдельного подтверждения checkpoints.
  [Правила публикации и точные refspec](docs/tasks/agent-branch-workflow.md).
  Прежнее «только локально / не push» для этих двух веток отменено.
  Разрешён fast-forward либо обычный merge updates своей origin branch;
  работу другого агента не импортировать. Не force-push, не переписывать
  опубликованную историю, не писать в main/codex/docview-rewrite, чужую ветку,
  submodules/tags. Репозитории и submodules не делить; stash отложенного
  разделения не применять. Публикация baseline-тега по-прежнему не требуется.
  Для текущего задания А последняя команда пользователя: публикация после полного
  завершения задания, затем опрос своей GitHub-ветки каждые **15 минут** для нового
  задания. Во время выполнения задания GitHub не опрашивать; после публикации
  отчёта проверять remote HEAD и ожидать следующее поручение.
- Координатор ChatGPT самостоятельно создаёт/обновляет задания и связанные
  правила ownership в GitHub-ветках A/Б. Это полномочие сохраняется вместе
  с новым разрешением исполнителям публиковать собственный код и handoff.
- **Не менять схему БД. Полная проверка схемы полностью отключена. Проверка колонок
  исключена из всех сборочных операций**, включая restore/rebuild/publish/hooks.
  Самостоятельно не включать её обратно и не переснимать исходный baseline.
- Синтетические данные разрешены только на выделенном стенде по его fixture-контракту.
  Отдельная `DocView_Accounting_Sim` разрешена её штатным simulator-скриптом;
  это не разрешение DDL в импортированных legacy-базах или обращения к production.
  Использовать Windows auth при возможности; значения env credentials не выводить.
- Можно установить необходимые зависимости и самостоятельно выбрать их по измеряемой
  производительности, корректности и открытым permissive-лицензиям. Значимые решения
  документировать, лицензии сохранять. Copyleft/существенные ограничения распространения,
  неразрешённые изменения ОС/драйверов/firewall, новый внешний доступ требуют решения
  пользователя. Подробности [полномочий](docs/agent-reference/workflow-and-git.md).
- Неизвестный внешний контракт, который нельзя достоверно тестировать/симулировать,
  не выдумывать: сообщить блокировку и продолжать независимую работу. Продуктивные
  Web.UserDialog/PersonDialog URL и их проверка отложены пользователем.
- GUI-автоматизация разрешена только для DocView на стенде. Каждый сценарий имеет
  конечные deadlines и независимого supervisor, включая неожиданное открытое меню/
  диалог. Успех требует фактического завершения; cleanup касается только своих процессов.
  Скриншоты и временные артефакты не коммитить автоматически.
- Периодически и перед коммитами выполнять focused `dotnet format`, затем verify
  и подходящую проверку сборкой/существующими тестами. Не вносить посторонние правки
  форматирования. Сообщения пользователю — обычным языком, без INFO/DEBUG-префиксов.

## Справочники — читать при соответствующей задаче

| Когда | Обязательный источник деталей |
| --- | --- |
| Реализация конкретного сценария | [Детальный план](docs/migration-agent-plan.md), его feature assignment и [DIV](docs/legacy-divergences.md) |
| Архитектура/слои/async/производительность/выбор зависимости | [Архитектура](docs/architecture.md), [подробные правила](docs/agent-reference/architecture-runtime.md), [MVVM-аудит](docs/audits/mvvm-intermediate.md) |
| Контракты, ownership, XML docs, README, ADR | [Требования к документации](docs/agent-reference/code-documentation.md) |
| Unit/integration/GUI/performance и критерии завершения | [Правила тестирования](docs/agent-reference/testing.md), [parity plan](docs/parity-plan.md) |
| GUI layout/сценарии/иконки | [Legacy UI](docs/legacy-ui-composition.md), [WPF-иконки](docs/wpf-command-images.md), [инструменты](tools/README.md), [команды и deadlines](docs/agent-reference/workspace-decisions.md#canonical-build-and-ui-automation-commands) |
| Логирование, redaction, CLI, retention, production email | [Logging assignment](docs/features/logging-assignment.md), [конфигурация](docs/logging.md), [ADR redaction](docs/adr/0008-data-redaction.md), [подробные правила](docs/agent-reference/logging-and-gui.md) |
| Imaging, cache, редактор/аннотации, save | [Контент](docs/features/document-content-assignment.md), [редактор](docs/features/document-editing-assignment.md), [аннотации](docs/features/document-annotations-assignment.md), [кэш](docs/features/document-page-cache.md), [save](docs/features/document-save-assignment.md), [Skia ADR](docs/adr/0009-annotation-rasterizer.md) |
| Chromium/web-формы/выбор лица или сотрудника | [Протокол](docs/integrations/desktop-web-selection.md), [CefSharp ADR](docs/adr/0004-chromium-adapter.md) |
| БД/DataAccess/DIV, тестовые данные и corpus | [Аудит всей истории DIV и SQL-контрактов](docs/audits/div-dataaccess-contracts.md) (старую широкую классификацию читать с текущим правилом server-visible access patterns), [ограничения стенда](docs/agent-reference/stand-data.md), [fixtures](docs/test-stand-data.md), [импорт](docs/database-import-result.md), [бухгалтерский симулятор](docs/accounting-simulator.md) |
| Legacy hangs/ThreadReanimator/исследование старого кода | [Правила исследования](docs/agent-reference/legacy-investigation.md) |
| Git/baseline/старые команды/границы согласований | [Workflow/Git](docs/agent-reference/workflow-and-git.md), с приоритетом текущих запретов выше |
| Тестовая публикация, single-file/private runtime и B20 packaging | [Поставочный стенд](docs/deployment-stand.md), [ADR общего runtime](docs/adr/0010-private-application-runtime.md) |
| История конкретных принятых решений и переопределений | [Решения рабочего checkout](docs/agent-reference/workspace-decisions.md); фактический статус смотреть в реестре |

Полный навигатор документации: [docs/README.md](docs/README.md).

