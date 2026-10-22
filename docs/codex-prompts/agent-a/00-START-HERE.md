# А64 — обязательные исправления по review checkpoint

22.10.2026. Пользователь добавил в [текущее задание А64](../../tasks/agent-a-unified-send-export-64-2026-10-21.md) **R64-C01: сохранность HTML при редактировании письма** и **R64-C02: группировка документов по identity вместо названия**.
Оба пункта обязательны для полной приёмки, вместе с оставшимися Archive/Pdf/Large/UI проверками. Владение текущего А64 и ветка codex/docview-rewrite сохраняются; Б не получает новую независимую ветку. Обновление задания само по себе не запускает остановленные процессы.
[Review](../../audits/agent-a-unified-send-export-64-2026-10-21/coordinator-review-2026-10-22.md). Чёрный край TIFF остаётся OPEN; не выдавать диагностику за исправление. Protected/Native/cacheOFF/SQL0+120/факсы paused и модельные назначения ниже сохранены; поставку не публиковать.

---

# Дополнение А64 — чёрный край TIFF справа/снизу

22.10.2026. **А ACTIVE, codex/docview-rewrite; Б WAIT.** [Диагностика и исправление TIFF](../../tasks/agent-a-tiff-edge-64-2026-10-22.md).
После узкой правки разрыва toolbar локализовать и исправить чёрную линию на краях некоторых TIFF. Причина пока не подтверждена: определить первый этап появления линии, не обрезать/закрашивать края и не удалять настоящее содержимое.
Затем сразу продолжить и завершить А64 — единую форму Email/Disk с редактированием как в legacy. При отсутствии воспроизводимого исходника подготовить точную диагностику и продолжить независимые части А64, не объявляя TIFF исправленным. Прежние ограничения, модельные назначения и обычный push rewrite сохраняются; дистрибутив не публиковать.

---

# А64 ACTIVE — исправить разрыв панели, затем завершить общую форму

22.10.2026. **А ACTIVE в codex/docview-rewrite**, Б WAIT. [Дополненное задание А64](../../tasks/agent-a-unified-send-export-64-2026-10-21.md).
Сначала устранить большой пустой промежуток между основной панелью и командами изображения: они должны идти подряд слева, а не в двух равных колонках. Проверить широкое окно и overflow на узком.
**После этого сразу продолжить А64, без ожидания нового задания:** одна форма Email/Disk как в legacy, разные шапки, общее тело и обязательное редактирование с фактическим результатом в файлах/вложениях. Сдача toolbar на 6c4ba80d не завершает А64.
Обычный push rewrite разрешён, новая ветка не нужна. Промежуточный commit панели не означает переход в WAIT. После полной сдачи А64 — review. Protected/Native/cacheOFF/SQL0+120/факсы paused сохраняются; дистрибутив не публиковать. Публикация инструкции сама по себе не запускает внешний процесс агента.

---

# А64 ACTIVE — единая форма Email / выгрузки на диск как в legacy

21.10.2026. **А ACTIVE A64 в codex/docview-rewrite**, без новой ветки; **Б WAIT**. [Задание](../../tasks/agent-a-unified-send-export-64-2026-10-21.md).
Прямое уточнение пользователя: это ОДНА форма, меняется шапка (получатели Email / папка Disk); общая рабочая область и обязательное редактирование изображений перед отправкой/выгрузкой — интерфейсно и логически как в legacy. Два отдельных похожих окна и косметическая стилизация не выполняют задачу.
А единолично владеет необходимыми form/editor integration/output/mail changes; ordinary push rewrite разрешён. Базовый product А63 принят, не откатывать. Целевые actual GUI проверки обоих режимов разрешены, без реальных писем/production writes/Full/soak. Protected host не читать/менять/хешировать; факсы paused, Native/cacheOFF/SQL0+120/lifetime/focus сохранить. Дистрибутив не публиковать.
Этот блок заменяет WAIT_NEXT_TASK ниже. После сдачи — coordinator review; публикация не запускает внешнего агента.

---

# А63 принят в проверенном объёме — ожидание следующего задания

21.10.2026. **А WAIT_NEXT_TASK, Б WAIT**. [Заключение координатора](../../audits/memory-source-review-63-2026-10-21/coordinator-review.md): reviewed `a9afc2d2`, product `668e46a6`; блокирующих замечаний по А63 не найдено. R63-01/02/03/04 приняты в указанном scope, live acceptance/A61/прочие ограничения остаются OPEN. Старое ACTIVE А63 ниже — история; работу автоматически не продолжать.
Изменения уже в codex/docview-rewrite, новый merge/ветки не требуются. Дистрибутив не публиковать без отдельного запроса. Protected/факсы/SQL0+120/Native/cacheOFF/сохранность local work сохраняются. Публикация статуса не запускает внешнего агента.

---

# А63 — исправления снимков TIFF/PDF после review

20.10.2026. **А ACTIVE A63 непосредственно в codex/docview-rewrite**, без новой ветки; **Б WAIT**. [Текущее задание](../../tasks/agent-a-memory-source-review-fixes-63-2026-10-20.md) · [Review](../../audits/memory-source-review-63-2026-10-20/coordinator-review.md).
База `46e2c9080fb2fcc0a2c9f7c97449a48f0dde6b80`. Приоритет: восстановить compatible read/уведомление при устаревших DB size/pages; стандартный профиль больших snapshots; причина и исправление PDF child-random-page regression; проверяемые bytes/budgets/release в диагностике. Одно лишь DB size/page mismatch не доказывает устаревшую реплику; строгость записи и подтверждённую invalidation сохранить.
А единственный владелец необходимых source/session/decoder/IPC/config/diagnostics правок. Обычные commits/push rewrite разрешены. Узкие изолированные проверки разрешены, без Full/soak/production writes; дистрибутив не публиковать. Protected/факсы/SQL0+120/cacheOFF/Native/сохранность local work и текущая поставка сохраняются. A61 gaps отдельно OPEN.
Этот блок и А63 имеют приоритет над историческим ACTIVE A62 ниже; старое задание сохраняет остальные границы. После итогового push — coordinator review. Публикация не запускает внешний процесс агента.

---

# A62 — исходные TIFF/PDF в памяти, без дискового кеша

19.10.2026. **А ACTIVE A62 непосредственно в codex/docview-rewrite**, новая ветка не нужна. [Задание](../../tasks/agent-a-memory-image-source-62-2026-10-19.md): точный неизменяемый снимок сжатых исходных bytes в RAM, общий lifetime для просмотров/миниатюр, ограничение памяти, освобождение source file после admission, отсутствие page-triggered SQL и повторных чтений с шары. Никаких временных исходников или скрытого spill на диск. Native — основной backend; FullPageCacheEnabled=false сохранить. **Б WAIT**. [Review](../../audits/imaging-review-62-2026-10-19/coordinator-review.md): новые TIFF/PDF/RGB изменения приняты scoped; старые A61 menu gaps остаются OPEN, не объявлять их закрытыми. А единолично владеет необходимыми source/session/IPC/decoder/composition изменениями по A62; целевые изолированные проверки разрешены, без Full/soak/production writes. Ordinary push rewrite разрешён; protected/факсы/SQL120/SQL0/сохранность local work и состав поставки сохраняются. Дистрибутив сейчас не публиковать. Это назначение имеет приоритет над историческим ACTIVE A61 ниже; публикация не запускает внешний процесс агента.

---

# А61 — меню отдельного просмотра Ctrl+W

14.10.2026 19:26 МСК. Пользователь уточнил: меню **окон просмотра документа, открытых через Ctrl+W**, должно соответствовать меню главного окна в части действий с конкретным документом; сверять legacy. **А ACTIVE**, работает непосредственно в **codex/docview-rewrite**; новая ветка не нужна. После завершения текущего POSTMERGE60-NOGUI перейти к [А61](../../tasks/agent-a-ctrlw-document-menu-61-2026-10-14.md), без повторения уже законченной проверки. Б ожидает. А единолично владеет необходимыми Ctrl+W host и общими menu modules для этой задачи. Запрет прежнего postmerge-задания на новые menu changes заменён этим явным поручением; остальные ограничения сохраняются. Для новой UI-задачи разрешена только целевая изолированная Ctrl+W проверка, сам postmerge60 остаётся без GUI. Факсы/protected/SQL0+120 сохранить. Публикация задания не запускает агента.

---

# Merge60 выполнен — А проверяет integration без GUI

14.10.2026. Merge **50c8f32eb3f02740fd223ef0f2294ab8c14e2ba6**. R60-I01/R60-B04 закрыты в проверенном объёме. **А ACTIVE POSTMERGE60-NOGUI непосредственно в codex/docview-rewrite**, обычные commits/push для узких integration fixes разрешены; новую ветку не создавать. **Б WAIT_POSTMERGE60**. Новую product работу в старых agent ветках60 не вести. [Задание А](../../tasks/agent-a-postmerge-60-nogui-2026-10-14.md) · [Review](../../audits/merge60-2026-10-14/coordinator-review.md). Проверить поздний SMTP commit на actual merge только fake transports, без реальных писем/GUI/production SQL. Полная legacy parity и live gates остаются OPEN. Protected/факсы/SQL0+120/профиль поставки сохранены. Этот блок имеет приоритет над прежними ACTIVE/HOLD ниже. Публикация задания не запускает внешние процессы.

---

# Premerge60 — MERGE HOLD, конкретные исправления

14.10.2026, review по запросу16:41 МСК. **А ACTIVE R60-I01**: применить окончательные B handoffs в свои product hosts/display и проверить pinned combined source. **Б ACTIVE R60-B04**: отказ записи mail stub не должен прерывать отображение восстановленного изображения. [Приоритетное задание](../../tasks/premerge-fixes-60-2026-10-14.md) · [Review](../../audits/premerge-review-60-2026-10-14/coordinator-review.md). Старые A замечания закрыты; не переделывать. Полный menu parity ещё OPEN. Ветки60 прежние, ownership/protected/факсы/SQL0+120 сохранены. Product merge не выполнен, это обновление только документации. Внешние агенты публикацией не запускаются.

---

# Review60 — А принят; завершение legacy menus в прежних ветках

14.10.2026. А: три R60-A замечания закрыты scoped, **ACTIVE A60-MENU-HOSTS**. Б: x86 LegacyHost результат принят для описанного пользовательского случая, **ACTIVE B60-MENU-COMPLETE**; полные меню ещё OPEN. Выполнять [актуальное распределённое задание](../../tasks/agents-menu-completion-60-2026-10-14.md) и [review](../../audits/agents-review-60-2026-10-14/coordinator-review.md). Этот блок заменяет прежние статусы review/wait ниже. Ветки60 прежние; А host/Application hooks и итоговая combined проверка, Б menu consumers/ElectronicForms. Product merge не выполнен. Protected/факсы/SQL0+120/ownership сохранены. Публикация не запускает внешних агентов.

---

# Review A60 — доработки в прежней ветке

14.10.2026. А **ACTIVE A60-REVIEW-FIXES** в codex/agent-a-60-2026-10-14. Reviewed c5d30846 / product83ebb926: три замечания — отмена eager Scanner discovery обычной навигацией, несогласованные tree/grid при timeout папки, деградация миниатюры после поворотов и LRU eviction. А исправляет их до приёмки, сохраняя готовый row-selection и остальные изменения. **Б продолжает B60** в своей ветке; product paths сейчас не пересекаются, menu hooks по прежнему handoff. Merge не выполнен. Protected/факсы/SQL120/публикационный профиль и ownership60 сохраняются.

[Исправления А](../../tasks/agent-a-review-fixes-60-2026-10-14.md) · [Review](../../audits/agent-a-review-60-2026-10-14/coordinator-review.md)

---

# Этап60 ACTIVE — А: Сканер/миниатюры/строки; Б: меню/SignalR

14.10.2026, поручение пользователя10:47 МСК. **А ACTIVE A60** в **codex/agent-a-60-2026-10-14**: «Сканер» как раскрываемая папка, файлы выбранного каталога, синхронный поворот только целевой миниатюры и страницы, row selection без cell-focus scroll jump. **Б ACTIVE B60** в **codex/agent-b-60-2026-10-14**: полный legacy context-menu parity списков и причина/исправление исчезновения SignalR форм; учитывать пользовательское IE=Edge и кроссбраузерность. WAIT60 отменён. Единственный владелец общих list host/selection файлов — А; Б подключает menu modules через exact handoff А. Browser/ElectronicForms и menu composition — Б. Полный ownership обязателен. Целевые GUI проверки разрешены, общий стенд последовательно, без Full/soak. SQL0 на page/focus/rotation, shared cancellation fix59, protected, fax pause, central SQL120 и публикационный профиль сохраняются. Product push только в свою ветку, не integration/main. Публикация заданий не запускает внешних агентов.

[Задание А](../../tasks/agent-a-scanner-rotation-row-60-2026-10-14.md) · [Задание Б](../../tasks/agent-b-menus-signalr-60-2026-10-14.md) · [Ownership](../../tasks/parallel-60-2026-10-14.md)

Вы — агент А. Выполнять только своё задание; чужое читать для контрактов и границ. Открыть свой task и ownership до изменений.

---

# Этап60 — postmerge59 принят, отдельные ветки подготовлены

14.10.2026. Source база **6e94865cfe9d7f8b95b262accd830cb07e136969**, включая уже объединённое оформление Legacy/Light/Dark. **А WAIT_ASSIGNMENT60** в **codex/agent-a-60-2026-10-14**. **Б WAIT_ASSIGNMENT60** в **codex/agent-b-60-2026-10-14**. Пользователь попросил создать ветки; новых продуктовых заданий пока нет. Старые ACTIVE59/postmerge поручения завершены и автоматически не продолжаются. В integration/main/старые agent ветки новую работу не вносить; прежнее узкое разрешение postmerge push в integration закончено. Локальную работу сохранять, без reset/clean/force. После назначения задачи — обычный push только своей ветки; ownership задаётся отдельным поручением, до него shared files не менять. Факсы paused, protected host, central SQL120, base-only thumbnails, SingleInstance, актуальный профиль поставки и все постоянные ограничения сохраняются. Production SignalR/live SQL gates остаются OPEN. Эта публикация не запускает внешних агентов.

[Review](../../audits/postmerge-review-60-2026-10-14/coordinator-review.md) · [Ветки](../../tasks/parallel-60-2026-10-14.md)

---

# Merge59 выполнен — А проверяет integration без GUI

13.10.2026. Merge **2ac7beeeff43f581cb62dff66932e09aca1ecd42**. **А ACTIVE A-POSTMERGE59-NOGUI** непосредственно в **codex/docview-rewrite**: приоритетно проверить/исправить отмену общей начальной загрузки изображения, затем combined build/focused regressions. Обычные commits/push в integration разрешены только для этого задания; новую ветку не создавать. **Б WAIT_POSTMERGE59**, старые agent ветки59 завершены, новых product commits в них не делать. Исходный production SignalR incident и live SQL acceptance остаются OPEN. Это интеграция текущих результатов, не полная приёмка. GUI/Full/soak в postmerge59 не запускать. Protected/факсы/SQL120/профиль поставки сохраняются. Публикация задания не запускает внешних агентов.

[Задание А](../../tasks/agent-a-postmerge-59-nogui-2026-10-13.md) · [Review](../../audits/merge-59-2026-10-13/coordinator-review.md)

---

# Уточнение59/2 — А ACTIVE SQL и поворот страницы; Б ACTIVE UI/формы

13.10.2026 18:23 МСК. **А [SQL-PAGE-ROTATION-59](../../tasks/agent-a-sql-page-rotation-59-2026-10-13.md)** в codex/agent-a-sql-59-2026-10-13: данные отображения один раз при загрузке изображения; **выбор любой миниатюры/показ страницы —0 SQL**, включая первую непросмотренную страницу и возврат фокуса. Поворот только выбранной страницы. Старое WAIT А отменено, прежние per-page DB rechecks заменены новым пользовательским read/display lifecycle; fresh write preflight сохраняется.

**Б продолжает семь UI59 пунктов** в codex/agent-b-ui-forms-59-2026-10-13. [Обязательный ownership](../../tasks/ownership-ui-sql-59-2026-10-13.md): А sole editor всех PreviewViewModel/DocumentEditorViewModel (кроме protected host) и SQL/display session contracts; Б sole WPF/UI editor. B navigation shared-core fixes идут точным patch А, focus/WPF fixes А — точным patch Б. Широкое прежнее B59 владение этими A-файлами отменено. [Trace review](../../audits/sql-page-navigation-59-2026-10-13/trace-review.md). Целевые GUI проверки разрешены обоим, no Full/soak. Protected/факсы/SQL120/поставка и сохранность local work без изменений. Integration не править; внешние процессы публикацией не запускаются.

---

# Текущий этап59 — Б исправляет UI/формы, А ожидает SQL-задание

13.10.2026 18:11 МСК. [План59](../../tasks/parallel-ui-sql-59-2026-10-13.md) имеет приоритет над прежними назначениями ниже. **Б ACTIVE [UI/FORMS-59](../../tasks/agent-b-ui-forms-59-2026-10-13.md)** в **codex/agent-b-ui-forms-59-2026-10-13**. **А WAIT_USER_SQL_TASK** в **codex/agent-a-sql-59-2026-10-13**: пользователь даст задание позже; SQL сейчас не начинать. Общая source база `5ee360ab437feb4842ca4142fa72fcf9b26d2619`.

Б получает также прежние A-owned UI/composition/scanner/grid файлы только по B59; А их не меняет. Обычные push своего scope; integration/main/старые ветки не место новой работы. Прежнее разрешение А на postmerge push в integration прекращено. GUI разрешён Б для целевых B59 проверок. Protected host/факсы/SQL120/SingleInstance/base-only thumbnails и актуальный профиль поставки сохраняются. [Технический разбор лога](../../audits/ui-regressions-59-2026-10-13/log-triage.md). Публикация не запускает внешних агентов.

---

# Merge58 выполнен — А проверяет integration без GUI

13.10.2026. Merge **`8b4dbf8b3941aa9e6937eeef05903457d4da4a65`**, tree `6effe804fc802fc267eff23717a37b61201c0f12`, [review](../../audits/merge-58-2026-10-13/coordinator-review.md). R58-01/02/03 закрыты в проверенном объёме. **А ACTIVE [A-POSTMERGE58-NOGUI](../../tasks/agent-a-postmerge-58-nogui-2026-10-13.md)** непосредственно в **codex/docview-rewrite**, без новой ветки. Только проверка actual merge/build и необходимые минимальные integration fixes; GUI не повторять. **Б WAIT_POSTMERGE58**. Старые agent ветки57 завершены; новые product commits в них не делать.

SQL при перелистывании (PAGE-NAV-SQL-59) — **следующий этап по указанию пользователя**, сейчас не исправлять и не объявлять закрытым. Факсы/protected/SQL120/Managed/cacheOFF/SingleInstance/PUB-COMPOSITION-01 сохраняются. Runtime/production ограничения — в review. Исторические назначения ниже при конфликте не действуют. Публикация не запускает внешних агентов.

---

# Б58 принят — А завершает интеграцию и итоговую проверку

13.10.2026. [Итоговый review Б58](../../audits/premerge-review-58-2026-10-13/agent-b-final-review.md) имеет приоритет над историческими блоками ниже. **Б WAIT_A_FINAL_COMBINED_VALIDATION**: workflow дополнение закрыто, новых исправлений не назначено. Reviewed HEAD `07362c5bb59611ed677d33fa6c16449632ae12a9`; окончательный source/helper pin **`6722a1f8c394a38494937ad2d526c72dccef6e4f`**.

**А продолжает A58 в прежней ветке**: проверить финальную сборку с уже применённым в А d501e429b056f21614de4012a0362c23984444b0 точным handoff `docs/handoffs/agent-b-58/browser-icon-projects.patch` к обоим browser .csproj (ApplicationIcon + EmbeddedResource LogicalName `DocView.Browser.Icon`). В А d501e429 записи обоих проектов проверены, повторно применять patch не нужно. Затем финальный pinned combined check А + Б6722 и отчёт A58. Proof Б использует А1a9, не последующие изменения Аcd940. 40 targeted tests и MSHTML owner/popup icons приняты по evidence; Chromium runtime NOT_RUN. Product merge пока не выполнен. Ownership/protected/SQL120/fax/PUB-COMPOSITION-01 сохраняются; эта публикация не запускает внешние процессы.

---

# Review Б58 — основные исправления приняты, workflow дополнение

13.10.2026. [Review Б58](../../audits/premerge-review-58-2026-10-13/agent-b-followup-review.md): R58-03 закрыт scoped, основные B panel producers приняты. **Б ACTIVE [узкое дополнение58](../../tasks/agent-b-workflow-panel-followup-58-2026-10-13.md)**: actual routes в ElectronicFormCreationViewModel/EditorViewModel, затем native icon handoff по новому A1a9b5379d9f8507a2cdad4fc77ac99084079fa68. А продолжает своё58 и итоговую combined validation после нового B pin. B reviewed cb56079f0525fddf9d2c1967846d845542d1f2cf, source/helper afa4c159228096f14d40678bca0d00320ac85a8b; его evidence использовал старый A6ffa, не новое A implementation. Signature producer — DocumentSignaturesViewModel (Active), не panel VM. Ветки/ownership прежние; merge не выполнен. Факсы/protected/SQL120/PUB-COMPOSITION-01 сохраняются. Внешние процессы этой публикацией не запускаются.

---

# Review58 — merge пока заблокирован, исправления в прежних ветках

13.10.2026. [Review58](../../audits/premerge-review-58-2026-10-13/coordinator-review.md): source-confirmed R58-01 stamp refresh не подключён к UI queue; R58-02 panel routes/standalone registration незавершены; R58-03 fragment builder/router расходятся. **А ACTIVE [A58](../../tasks/agent-a-premerge-corrections-58-2026-10-13.md)**, **Б ACTIVE [B58](../../tasks/agent-b-premerge-corrections-58-2026-10-13.md)**. Ветки прежние57, работа возобновлена только для исправлений58; после отчёта новый review. Product merge НЕ выполнялся. А shared UI/composition/panels и ElectronicFormWorkflowWindow panel lifecycle; Б producers/display/URL/native. Validation на exact pinned combined snapshot, без импорта чужих product файлов в свои commits; финальный scoped combined прогон А. Protected/SQL120/base-only/fax pause/PUB-COMPOSITION-01 сохраняются. Integration/main/чужие ветки не менять. Публикация задания не запускает внешних агентов.

---

# Дополнение57/5 — обязательный выбор состава поставки

13.10.2026 12:56 МСК. Перед публикацией дистрибутива спросить пользователя, включать ли **BrowserHost, LegacyBrowserHost, Runtime и deployment**, каждую опцию отдельно. Уже заданный пользователем состав этой поставки/действующий профиль повторно не подтверждать. **Без Runtime означает установленный системный .NET 10 Desktop Runtime x64** и соответствующую framework-dependent сборку всех включённых процессов, а не удаление папки из private-runtime пакета. [Полное общее требование PUB-COMPOSITION-01](../../tasks/publication-composition-requirements-2026-10-13.md). Это не запрос разрешения на обычные build/test/Git push и не команда публиковать сейчас. Общие publish/build изменения у А, browser handoff у Б; текущие задачи/ветки сохраняются.

---

# Дополнение57/4 — формы/legacy URL

Прочитать [browser ownership B57-05…07](../../tasks/agent-b-electronic-forms-57-2026-10-13.md): А сохраняет MainWindow/surfaces/composition и WPF wait projection/observation; native Browser files Б. Ваши icon/cursor hooks туда передать точным handoff, не править вдвоём. Source/runtime causal evidence отдельно, SignalR причина пока гипотеза; constant connection не владеет main-load cursor. Ветки/прочие назначения57 прежние.

---

# Дополнение57/3 — stamp removal refresh

Применить при необходимости точный UI handoff Б по [B57-04](../../tasks/agent-b-stamp-removal-refresh-57-2026-10-13.md). Non-UI signature producer у Б; ваши A57-01…09 сохраняются. Ветки прежние, общий отчёт57 дополнить этим пунктом.

---

# Дополнение57/2 — прочитать до продолжения

В текущий пакет включены [A57-06…09](../../tasks/agent-a-shell-cursor-variants-57-2026-10-13.md): legacy application icons, X→minimize/explicit Exit, ожидание только своей панели, legacy variant tiles/date/order. Узкое изменение общего cursor/необходимого additive Activity owner routing теперь ваше, frozen deadline/SQL120 сохраняются. Ветки/основное задание57 прежние, новым сообщением не запускаются процессы.

---

# Агент А — ACTIVE revision57

Ветка **codex/agent-a-scanner-ui-57-2026-10-13**. Product база **9b1643a2680d313c4e9d768225d5fd3e19abceb1**. Сохранить local/untracked/experiments и безопасно перейти в свою новую ветку. Работу в codex/docview-rewrite и старых agent branches прекратить; не merge/force/reset/clean/rebase.

1. [Текущее задание](../../tasks/agent-a-scanner-ui-57-2026-10-13.md).
2. [Общий план/ownership57](../../tasks/parallel-scanner-pdf-sql-57-2026-10-13.md).
3. [Review и распределённые замечания](../../audits/postmerge-review-57-2026-10-13/coordinator-review.md).

Сканер/eager subtree, общий список и профиль, скрытие правых panes при0/>1 selection, левый поворот/edit icon. Б одновременно исправляет thumbnail/navigation state/PDF/SQL; не менять его state/cache files.
Обычный push только своей новой ветки. По завершении report.md/json по задаче и stop for review. Protected host не читать/менять, факсы paused. Старые инструкции ниже исторические при конфликте, A55/A56/B WAIT более не активны.

---

# Актуальное назначение56 revision2 — 12.10.2026 22:25 МСК

**Сейчас выполнить A55 + [A-THUMBNAIL-SQL-56](../../tasks/agent-a-thumbnail-sql-56-2026-10-12.md) непосредственно в codex/docview-rewrite.** Исправления миниатюр переданы вам из бывшего B56 целиком и включены в текущую проверку merge. Новую ветку не создавать, не ждать отдельного разрешения или review для этой реализации. Общий аудит SQL больше вам не назначен. Обычные commits/push integration разрешены в этом расширенном scope; после обоих отчётов остановиться для review. [План56 revision2](../../tasks/parallel-sql-optimization-56-2026-10-12.md) заменяет старое распределение ниже. Protected file/frozen cursor/SQL120/fax pause прежние.

---

# Следующее задание56 — пока не начинать

Сейчас завершить A55 непосредственно в codex/docview-rewrite. После принятия проверки координатором и выделения отдельной ветки выполнить [A56 — анализ и оптимизация DB обращений](../../tasks/agent-a-sql-optimization-56-2026-10-12.md). [Общий план56/ownership](../../tasks/parallel-sql-optimization-56-2026-10-12.md). Новые ветки пока не созданы, старые feature branches для новых задач не использовать. Это очередь задач, не разрешение начать её в integration. Прочитать обновлённые START/state при активации.

---

# А — постпроверка merge55 в codex/docview-rewrite

[Задание55](../../tasks/agent-a-postmerge-55-2026-10-12.md), [review](../../audits/merge-55-2026-10-12/coordinator-review.md). Merge fc66573c4af99e7753f2eff55d845eb6f3038084. Перейти безопасно, сохранить local/untracked; новая ветка не нужна. Обычные integration commits только minimal merge corrections/tests/report. Б WAIT. Прежние A53/A54 завершены.

---

# А — ACTIVE A54: SQL confirmation receipts

[Задание A54](../../tasks/agent-a-sql-receipts-54-2026-10-12.md). Прежний WAIT снят. Продолжить свою текущую ветку,10files non-fax scope и targeted tests. Новая работа отдельна от принятого A53; незавершённые commits не должны задерживать следующий merge принятого A53+B54. Подробности pins/границ в задании, Б не трогать.

---

# А — A53 принят scoped; ожидать review Б54

[Review54](../../audits/premerge-review-54-2026-10-12/coordinator-review.md). R53-01 закрыт в назначенном scope. Новых product задач нет, не начинать широкое расследование; сохранить local/untracked. После исправления Б и coordinator merge будет отдельная постпроверка. Integration/main не менять.

---

# Агент A — review53: исправления перед merge

[Текущее задание53](../../tasks/agent-a-premerge-corrections-53-2026-10-12.md) и [review](../../audits/premerge-review-53-2026-10-12/coordinator-review.md) выше исторических указаний. Работать в своей прежней ветке, сохранить local/untracked, после scoped исправления и отчёта остановиться для review. Merge выполняет координатор при снятии блоков.

---

# Агент А — revision52, работа возобновлена в прежней ветке

[Новое задание A52](../../tasks/agent-a-desktop-completion-52-2026-10-12.md) и [общая карта владения52](../../tasks/parallel-completion-52-2026-10-12.md) обязательны. Ветка **codex/agent-a-forms-ui-2026-10-12**, продолжить свой текущий product; новые branches не создавать. Сохранить local/untracked, обычный push только своей ветки, no merge. Получить новые документы до начала.
Подключить common cursor через разрешённый exact двухфайловый prerequisite Б; исследовать новый fatal WPF и проверить возврат фокуса.
Ожидаемый отчёт: docs/audits/agent-a-desktop-completion-52-2026-10-12/report.md и report.json. После сдачи ждать review; старый WAIT завершён этим назначением. Ниже история, при конфликте действует52.

---

# Агент А — A-FORMS-UI-50

**Рабочая ветка: codex/agent-a-forms-ui-2026-10-12.** Перейти безопасно с сохранением local/untracked/experiments. В codex/docview-rewrite больше не писать.
1. Прочитать [своё задание](../../tasks/agent-a-forms-ui-50-2026-10-12.md).
2. Прочитать [общую карту владения/стыков](../../tasks/parallel-forms-found-tiff-2026-10-12.md) и верхний AGENTS.
3. Продолжить L49-01…06/08/09: формы/скрипты/late exit/logging, child foreground, legacy variants/signatures/file folders, viewer zoom и cursor загрузки страницы.
**L49-07/TIFF/stamp-render, Found list и общий DB wait переданы Б.** Уже начатое в этом scope сохранить и передать точным handoff, не продолжать параллельно.
SignalR самостоятельный post-load и не влияет на wait. Б активен в своей ветке; не менять его файлы. Ordinary push только сюда, no merge. Отчёт docs/audits/agent-a-forms-ui-50-2026-10-12/report.md/json.
Факсы/close122 paused, остальные постоянные правила действуют. После handoff ждать review. Все назначения ниже исторические.

---

# Срочное дополнение L49-06…09, 12.10.2026 14:22–14:25 МСК

До продолжения прочитать [новые требования](../../tasks/agent-a-legacy-interaction-followup-2026-10-12.md) и [разбор журналов](../../audits/electronic-forms-tiff-2026-10-12/triage.md).
В той же codex/docview-rewrite: отказы форм/скриптов/late host exit и достаточная диагностика, отдельный loading cursor, реальные TIFF cases и поле масштаба просмотра. SignalR запускается самой формой после загрузки и никак не связан с waiting cursor. Первые пять пунктов L49 сохраняются.
Scope расширен на перечисленные read/render/Wang/stamp failures; Б остаётся WAIT. Не возобновлять Full/fax/close122. Отчёт дополнить статусами L49-06…09 и диагностическим покрытием JSONL.

---

# Агент А — A-LEGACY-INTERACTION-49

Работать **в codex/docview-rewrite**, исходный checkpoint **226297956c4ca73a895bbc35055750811e5dc09a**. Новую ветку не создавать.
Выполнить [полное задание](../../tasks/agent-a-legacy-interaction-2026-10-12.md) и верхний AGENTS.

1. Все дочерние окна: исправить потерю foreground при закрытии, включая вложенные/async маршруты.
2. Электронные формы: установить и устранить причину неработающих скриптов, подтвердить реальное действие, а не только Loaded.
3. Legacy ListView вариантов изображения/электронной формы.
4. Legacy вид и функции подписей документа и изображения.
5. Legacy основной workspace внешних файлов/системных и сканерных папок.

Обычный integration push в пределах этого scope разрешён. Целевые GUI проверки **разрешены для нового задания**, старое no-GUI было только проверкой merge. Full/soak/profiler/fax/close122 не возобновлять. Legacy сначала исследовать, не подменять современным произвольным дизайном. Сохранить protected/local/untracked и все постоянные ограничения.

Отчёт: docs/audits/legacy-interaction-49-2026-10-12/report.md и report.json, отдельный статус каждого L49-ID, exact source/runtime evidence и честные остатки. После handoff остановиться. Б ожидает, параллельного владельца этих файлов нет.

[Результат предыдущего review](../../audits/merge-incident48-2026-10-12/coordinator-followup-2026-10-12.md). Прежние задания ниже — история, автоматически не продолжать.

---

# Агент А — текущее задание A-POSTMERGE-INC48-NOGUI

Перейти безопасно в **codex/docview-rewrite** и выполнить [проверку merge без GUI](../../tasks/agent-a-postmerge-incident48-nogui-2026-10-12.md). Exact merge **a5a30042281f5bee84a4ed264a7a8f772d6e0204**.
Обычный push в integration разрешён только для узких merge corrections/tests/отчёта. Новую ветку не создавать. GUI/DocView/--console/browser windows/profiler/Full/soak не запускать. Сохранить незавершённые parent tasks и все local/untracked; не возобновлять revision47 автоматически.
Полные границы — верхний AGENTS и [review](../../audits/merge-incident48-2026-10-12/coordinator-review.md). Отчёт в docs/audits/merge-incident48-2026-10-12/agent-a-report.md/json, затем ожидать назначения.

---

# Обязательное общее правило — DB-WAIT-CURSOR-01

В верхнем блоке AGENTS.md добавлено требование пользователя: **каждая операция с обращением к БД сопровождается курсором ожидания**. Реализовать общий механизм и desktop integration в текущем пакете до сдачи, с корректным восстановлением и учётом параллельных операций; критерии и границы описаны в AGENTS.md. Сохранить приоритет устранения падения и отказов, не создавать отдельную ветку.

---

# Дополнение INCIDENT-48/6…9

Прочитать [четыре новых замечания и критерии](../../tasks/test-session-followup-2026-10-12.md). После crash — новый документ из PDF; далее формы, фокус поиска, иконки дерева и упрощение page toolbar. Все четыре новых пункта в вашем UI/save scope; imaging файлы Б не править.

---

# Агент А — сначала INCIDENT-48

Прочитать [приоритетное задание](../../tasks/test-session-priority-2026-10-12.md), [разбор лога](../../audits/test-session-2026-10-12/triage.md) и верхний блок AGENTS.md.
Порядок: **INC48-1 UI crash → INC48-5 electronic forms → archive replacement47**. UI/формы/конфигурация и SQL form reader — ваш scope. Imaging/stamp исправления принадлежат Б.
Рабочая ветка прежняя. После scoped исправлений и проверок продолжить revision47 ниже; эти исходные задачи не отменены. Новое назначение выше конфликтующих ограничений revision47 только в явно указанном scope. Не выполнять merge и не возобновлять факсы/close122.

---

# Агент А — A-ARCHIVE-REPLACEMENT-47

Ветка **codex/agent-a-archive-replacement-2026-10-12**. Product baseline **d39c8cd35c4390089772b71376e85e2453d15c8a**.
Прочитать [задание](../../tasks/agent-a-archive-replacement-2026-10-12.md), [общий план и ownership](../../tasks/archive-replacement-image-fidelity-plan-2026-10-12.md) и корневой AGENTS.md.

Последовательно: source/contract decision → разрешённая реализация трёх replacement путей → legacy-shaped UI → focused tests/finite actual GUI → честный handoff/обычный push. Не повторять уже завершённую консоль и merge review. В integration больше не писать; новая отдельная ветка назначена пользователем 12.10.

ADR0007 не ослаблять молча. Неизвестный контракт оформить конкретным решением для координатора, закончить независимые части. Факсы paused, close122 отложен, protected host без отдельного разрешения не менять. Б независимо проверяет качество baseline; его source не импортировать. После сдачи ожидать нового назначения.
