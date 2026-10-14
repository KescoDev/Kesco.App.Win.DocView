# Merge60 выполнен — А проверяет integration без GUI

14.10.2026. Merge **50c8f32eb3f02740fd223ef0f2294ab8c14e2ba6**. R60-I01/R60-B04 закрыты в проверенном объёме. **А ACTIVE POSTMERGE60-NOGUI непосредственно в codex/docview-rewrite**, обычные commits/push для узких integration fixes разрешены; новую ветку не создавать. **Б WAIT_POSTMERGE60**. Новую product работу в старых agent ветках60 не вести. [Задание А](../../tasks/agent-a-postmerge-60-nogui-2026-10-14.md) · [Review](../../audits/merge60-2026-10-14/coordinator-review.md). Проверить поздний SMTP commit на actual merge только fake transports, без реальных писем/GUI/production SQL. Полная legacy parity и live gates остаются OPEN. Protected/факсы/SQL0+120/профиль поставки сохранены. Этот блок имеет приоритет над прежними ACTIVE/HOLD ниже. Публикация задания не запускает внешние процессы.

---

# Premerge60 — MERGE HOLD, конкретные исправления

14.10.2026, review по запросу16:41 МСК. **А ACTIVE R60-I01**: применить окончательные B handoffs в свои product hosts/display и проверить pinned combined source. **Б ACTIVE R60-B04**: отказ записи mail stub не должен прерывать отображение восстановленного изображения. [Приоритетное задание](../../tasks/premerge-fixes-60-2026-10-14.md) · [Review](../../audits/premerge-review-60-2026-10-14/coordinator-review.md). Старые A замечания закрыты; не переделывать. Полный menu parity ещё OPEN. Ветки60 прежние, ownership/protected/факсы/SQL0+120 сохранены. Product merge не выполнен, это обновление только документации. Внешние агенты публикацией не запускаются.

---

# Review60 — А принят; завершение legacy menus в прежних ветках

14.10.2026. А: три R60-A замечания закрыты scoped, **ACTIVE A60-MENU-HOSTS**. Б: x86 LegacyHost результат принят для описанного пользовательского случая, **ACTIVE B60-MENU-COMPLETE**; полные меню ещё OPEN. Выполнять [актуальное распределённое задание](../../tasks/agents-menu-completion-60-2026-10-14.md) и [review](../../audits/agents-review-60-2026-10-14/coordinator-review.md). Этот блок заменяет прежние статусы review/wait ниже. Ветки60 прежние; А host/Application hooks и итоговая combined проверка, Б menu consumers/ElectronicForms. Product merge не выполнен. Protected/факсы/SQL0+120/ownership сохранены. Публикация не запускает внешних агентов.

---

# Этап60 ACTIVE — А: Сканер/миниатюры/строки; Б: меню/SignalR

14.10.2026, поручение пользователя10:47 МСК. **А ACTIVE A60** в **codex/agent-a-60-2026-10-14**: «Сканер» как раскрываемая папка, файлы выбранного каталога, синхронный поворот только целевой миниатюры и страницы, row selection без cell-focus scroll jump. **Б ACTIVE B60** в **codex/agent-b-60-2026-10-14**: полный legacy context-menu parity списков и причина/исправление исчезновения SignalR форм; учитывать пользовательское IE=Edge и кроссбраузерность. WAIT60 отменён. Единственный владелец общих list host/selection файлов — А; Б подключает menu modules через exact handoff А. Browser/ElectronicForms и menu composition — Б. Полный ownership обязателен. Целевые GUI проверки разрешены, общий стенд последовательно, без Full/soak. SQL0 на page/focus/rotation, shared cancellation fix59, protected, fax pause, central SQL120 и публикационный профиль сохраняются. Product push только в свою ветку, не integration/main. Публикация заданий не запускает внешних агентов.

[Задание А](../../tasks/agent-a-scanner-rotation-row-60-2026-10-14.md) · [Задание Б](../../tasks/agent-b-menus-signalr-60-2026-10-14.md) · [Ownership](../../tasks/parallel-60-2026-10-14.md)

Вы — агент Б. Выполнять только своё задание; чужое читать для контрактов и границ. Открыть свой task и ownership до изменений.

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

Выполнить также [B57-05…07](../../tasks/agent-b-electronic-forms-57-2026-10-13.md). Browser/ElectronicForms behaviour/native implementation теперь ваши; functional forms fixes до расширения остаточного SQL аудита, остальные57сохраняются. Source/runtime causal evidence отдельно, SignalR причина пока гипотеза; constant connection не владеет main-load cursor. Ветки/прочие назначения57 прежние.

---

# Дополнение57/3 — stamp removal refresh

Выполнить также [B57-04](../../tasks/agent-b-stamp-removal-refresh-57-2026-10-13.md): после confirmed снятия подписи обновить full-frame/ROI без сброса base thumbnails. Core signature producer ваш; UI стык передать А. Ветки прежние, общий отчёт57 дополнить этим пунктом.

---

# Дополнение57/2 — прочитать до продолжения

А получил [A57-06…09](../../tasks/agent-a-shell-cursor-variants-57-2026-10-13.md) и owns UI/native panel cursor/необходимый additive DatabaseActivity routing. Вы продолжаете B57 в своей ветке; эти shared files не менять, producer hooks через exact handoff. Free document navigation/cancellation должно согласоваться с panel cursor. SQL120/deadline unchanged. Ветки/основное задание57 прежние, новым сообщением не запускаются процессы.

---

# Агент Б — ACTIVE revision57

Ветка **codex/agent-b-pdf-navigation-sql-57-2026-10-13**. Product база **9b1643a2680d313c4e9d768225d5fd3e19abceb1**. Сохранить local/untracked/experiments и безопасно перейти в свою новую ветку. Работу в codex/docview-rewrite и старых agent branches прекратить; не merge/force/reset/clean/rebase.

1. [Текущее задание](../../tasks/agent-b-pdf-navigation-sql-57-2026-10-13.md).
2. [Общий план/ownership57](../../tasks/parallel-scanner-pdf-sql-57-2026-10-13.md).
3. [Review и распределённые замечания](../../audits/postmerge-review-57-2026-10-13/coordinator-review.md).

Keyboard selection, PDF cache/render и оставшаяся SQL оптимизация. А одновременно делает scanner/lists/surfaces/Commands.cs; в его файлы только exact handoff. TIFF gains/thumbnail batch/no-per-page-SQL сохранить.
Обычный push только своей новой ветки. По завершении report.md/json по задаче и stop for review. Protected host не читать/менять, факсы paused. Старые инструкции ниже исторические при конфликте, A55/A56/B WAIT более не активны.

---

# Актуальное назначение56 revision2 — 12.10.2026 22:25 МСК

**Пока WAIT_POSTMERGE55.** Бывшие исправления миниатюр B56 переданы А для выполнения прямо сейчас в integration. Ваше следующее задание — [B-SQL-OPTIMIZATION-56](../../tasks/agent-b-sql-optimization-56-2026-10-12.md), после принятия проверки/исправлений А и назначения отдельной ветки. До активации product работу не начинать; planned branch codex/agent-b-sql-optimization-56 пока не создана. [План56 revision2](../../tasks/parallel-sql-optimization-56-2026-10-12.md) заменяет старое распределение ниже. Protected file/frozen cursor/SQL120/fax pause прежние.

---

# Следующее задание56 — пока не начинать

Сейчас WAIT_POSTMERGE55. После принятия проверки координатором и выделения отдельной ветки выполнить [B56 — пакетные данные миниатюр, отрисовка без SQL](../../tasks/agent-b-thumbnail-sql-56-2026-10-12.md). [Общий план56/ownership](../../tasks/parallel-sql-optimization-56-2026-10-12.md). Новые ветки пока не созданы, старые feature branches для новых задач не использовать. Это очередь задач, не разрешение начать её в integration. Прочитать обновлённые START/state при активации.

---

# Б — WAIT_POSTMERGE55

[Review merge55](../../audits/merge-55-2026-10-12/coordinator-review.md): B54 принят и включён в fc66573c4af99e7753f2eff55d845eb6f3038084. Сейчас А проверяет integration. Новую product/validation работу не начинать до следующего задания; сохранить local/untracked. Старые ACTIVE ниже завершены.

---

# Б — B54: устранить transient retry внутри одного demand

[Задание54](../../tasks/agent-b-transient-thumbnail-corrections-54-2026-10-12.md), [review](../../audits/premerge-review-54-2026-10-12/coordinator-review.md). В той же ветке; один узкий defect и regression, без Full/GUI48/corpus. После ordinary push остановиться для review. А ждёт.

---

# Агент B — review53: исправления перед merge

[Текущее задание53](../../tasks/agent-b-premerge-corrections-53-2026-10-12.md) и [review](../../audits/premerge-review-53-2026-10-12/coordinator-review.md) выше исторических указаний. Работать в своей прежней ветке, сохранить local/untracked, после scoped исправления и отчёта остановиться для review. Merge выполняет координатор при снятии блоков.

---

# Агент Б — revision52, работа возобновлена в прежней ветке

[Новое задание B52](../../tasks/agent-b-thumbnail-completion-52-2026-10-12.md) и [общая карта владения52](../../tasks/parallel-completion-52-2026-10-12.md) обязательны. Ветка **codex/agent-b-found-tiff-2026-10-12**, продолжить свой текущий product; новые branches не создавать. Сохранить local/untracked, обычный push только своей ветки, no merge. Получить новые документы до начала.
Исправить полную цепочку base-only миниатюр: session wrappers/editor render/cache/filter/scheduler теперь прямо ваши. Закрыть три failing tests и actual viewer/editor acceptance.
Ожидаемый отчёт: docs/audits/agent-b-thumbnail-completion-52-2026-10-12/report.md и report.json. После сдачи ждать review; старый WAIT завершён этим назначением. Ниже история, при конфликте действует52.

---

# Агент Б — B-FOUND-TIFF-50, работа возобновлена

**Рабочая ветка: codex/agent-b-found-tiff-2026-10-12.** Перейти безопасно, сохранив local/untracked/evidence.
1. [Задание Б](../../tasks/agent-b-found-tiff-50-2026-10-12.md).
2. [Общий plan/ownership](../../tasks/parallel-forms-found-tiff-2026-10-12.md), верхний AGENTS.
3. [Разбор журналов](../../audits/electronic-forms-tiff-2026-10-12/triage.md).

Исправить вид Found списка, зависающий cursor после перехода/загрузки Found, отображение TIFF со штампами/аннотациями. L49-07 целиком ваш; сначала конкретный SourceEvidence defect, затем Wang и достаточная структурная диагностика. **Исходные TIFF недоступны; не ждать/не требовать их**, использовать source/structural fixtures/новые логи с честным REAL_NOT_VERIFIED.
Общий DatabaseActivity/DatabaseWaitCursor — ваш; browser/forms/focus/signature UI/MainWindow.cs — А. Стыки через exact handoff, не менять один файл вдвоём. Ordinary push только своей ветки, no merge.
Отчёт docs/audits/agent-b-found-tiff-50-2026-10-12/report.md/json; после handoff ждать review. Факсы/close122/Full paused.
Прежний WAIT и assignments ниже исторические и не ограничивают новое B50 в его scope.

---

# Агент Б — WAIT_LEGACY_INTERACTION49

Пять новых пользовательских исправлений назначены **А в codex/docview-rewrite**: [задание](../../tasks/agent-a-legacy-interaction-2026-10-12.md).
Не начинать product/validation, GUI/Full/fidelity и старые задачи без отдельного назначения; сохранить свои local/untracked/evidence. Новые ownership А охватывают перечисленные в задании UI/browser/file-navigation файлы, включая ранее внесённый вами внешний файловый маршрут.
Факсы paused, close122 отложен. Публикация не запускает процессы. Старые ACTIVE инструкции ниже исторические.

---

# Агент Б — WAIT_POSTMERGE_INC48

Ваш checkpoint **986ae8bf1aa81d2a199ba7a2b9f97bf6c2f67f12** объединён с А в **a5a30042281f5bee84a4ed264a7a8f772d6e0204**, ветка codex/docview-rewrite.
Пользователь поручил следующую проверку А **без GUI-сценариев**. До нового назначения не продолжать product/validation, fidelity matrix, Full/GUI и прежние задачи автоматически; сохранить local/untracked и свои evidence.
[Review и открытый backlog](../../audits/merge-incident48-2026-10-12/coordinator-review.md). Факсы/close122 остаются отложены. Эта публикация не запускает процессы.

---

# Обязательное общее правило — DB-WAIT-CURSOR-01

Каждая операция с обращением к БД сопровождается курсором ожидания; полный контракт — верхний блок AGENTS.md. Общий механизм/desktop integration реализует А. Проверить свои DB/stamp пути и передать обходящие механизм места через отчёт/координатора; не менять общий UI/SQL executor параллельно с А. Независимую работу по текущему заданию продолжать.

---

# Уточнение INCIDENT-48/6…9

[Новые UI/save замечания](../../tasks/test-session-followup-2026-10-12.md) назначены А. Продолжать ваши annotations/stamps/integrity; новые WPF tree/paging/search/save файлы не брать. Если А передаст воспроизводимый PDF decoder defect, сначала согласовать точный file scope через координатора.

---

# Агент Б — сначала INCIDENT-48

Прочитать [приоритетное задание](../../tasks/test-session-priority-2026-10-12.md), [разбор лога](../../audits/test-session-2026-10-12/triage.md) и верхний блок AGENTS.md.
Порядок: **INC48-2 annotations → INC48-3 DB stamps → INC48-4 integrity → fidelity47**. Разрешены узкие product fixes из INCIDENT-48; blanket src read-only ниже к ним больше не применяется. Сохранить исходный failure и exact before/after pins.
Рабочая ветка прежняя. После scoped исправлений и проверок продолжить revision47 ниже; эти исходные задачи не отменены. Новое назначение выше конфликтующих ограничений revision47 только в явно указанном scope. Не выполнять merge и не возобновлять факсы/close122.

---

# Агент Б — B-IMAGE-FIDELITY-47

Ветка **codex/agent-b-image-fidelity-2026-10-12**. Product baseline **d39c8cd35c4390089772b71376e85e2453d15c8a**.
Прочитать [задание](../../tasks/agent-b-image-fidelity-2026-10-12.md), [общий план и ownership](../../tasks/archive-replacement-image-fidelity-plan-2026-10-12.md) и корневой AGENTS.md.

Работа возобновлена пользователем только для независимой TIFF/PDF/Wang/annotation/output-fault проверки. Не ждать ветку А: собрать неизменённый baseline двумя существующими вариантами в own outputs; exact runtime identity обязательна.
Product/read-write SQL/архивные замены не трогать. Собственные oracle/toolkit fixes разрешены; product findings передавать координатору. Старый Full benchmark и close122 не возобновлять. Факсы paused.
После matrix/negative controls/actual display+round-trip/output faults: report+safe receipts/toolkit smoke, обычный push своей ветки и ожидание следующего назначения.
