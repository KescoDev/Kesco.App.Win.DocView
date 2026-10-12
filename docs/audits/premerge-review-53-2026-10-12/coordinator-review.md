# Review A52/B52 — 12.10.2026, revision53

## Уточнение пользователя 12.10.2026 20:10 МСК — единая точка SQL timeout
CommandTimeout=120 задаётся централизованно на реальном command boundary общего исполнителя БД. Не устанавливать120 в каждом сервисе/форме и не создавать локальные SQL defaults.
R53-01 относится к преждевременному **внешнему cancellation всей операции**, а не к отсутствию локального CommandTimeout. Для чистого DB шага использовать центральный command timeout и caller/lifetime cancellation; старый дублирующий автоматический короткий deadline не должен обрывать SQL. Для mixed операции сохранять отдельный non-SQL budget и корректное владение; DatabaseAwareDeadline допустим как согласование фаз, не как ещё одна настройка SQL timeout. Выбирать минимальную правку по фактическому маршруту, не механически заменять60 таймеров.
Единственный default120, command execution/timeout diagnostics и connection timeout остаются ответственностью DataAccess/общей policy Б. Не переносить SQL-таймаут в presentation.

Поручение: проверить оба отчёта и выполнить merge при отсутствии блоков.
Решение: **MERGE_BLOCKED**, integration не изменён: b2fc9f36ffb008d6a3dfbd3859a2051fb5434678.

Проверены:
- А HEAD 4a0400501dfbe34c9dbf9b6836416a5dec446122; последний product 202d0e9726a3419ee3933549bdc90865f3eb0697, включая follow-up4a166133.
- Б HEAD 3ceb83a4e7cade3ac4cbe7a2f72c3c21279c5cf1; product92ceb0e311b147275598c29fa488d653f7b4f869.
- Отчёты/JSON, exact handoffs, source/diff SQL budgets, viewer/editor retry/scheduler/cache, desktop fatal diagnostics, пересечение changed paths.
Координатор не запускал Windows GUI/.NET: runtime результаты ниже — evidence агентов, source findings проверены самостоятельно.

## Принятый прогресс
Б: 148/148 focused tests каждого backend; actual viewer/editor TIFF/PDF и worker IPC; прежние3 failing tests закрыты. Viewer PageCountMismatch replay50 focus/layout изменений:0 дополнительных thumbnail decode/metadata calls, explicit refresh1attempt. Whole-project SQL120 сам Б не объявляет PASS.
А: общий DB/page cursor подключён;183 focused tests и58 logging tests в соответствующих receipts. Последний follow-up проверяет actual framework paused origin before unwind, полную передачу chunks1024, Error context1017/1018/1019, first-fatal/one-close. Ротация10MiB по прямому поручению пользователя.
Совместные product paths только DatabaseActivity и DatabaseWaitCursor, blobs совпадают. Отличия AGENTS/B-task — coordinator docs, не конфликт двух product implementations. Это ещё не build объединённого дерева.

## Блоки перед merge
### R53-01, А — SQL120: source-confirmed неполное подключение
ElectronicFormNavigationService.ResolveAsync по-прежнему создаёт linked CTS и CancelAfter10s перед ReadFormAsync/URL SQL. EmployeeProfileNavigation.ResolveAsync — CancelAfter30s перед reader.ReadAsync. Эти независимые CTS не регистрируются в DatabaseAwareDeadline и не приостанавливаются новым executor.
Следствие: CommandTimeout120 Б не защищает реальный SQL от более ранней отмены в этих пользовательских маршрутах.
A handoff прямо говорит HANDOFF_AVAILABLE_NOT_APPLIED; B передал60-file patch и inventory. Сам merge веток не применяет файл patch к product.
Исправление: [А53](../../tasks/agent-a-premerge-corrections-53-2026-10-12.md), применить/проверить свои SQL-bearing scopes, классифицировать mixed scopes; не менять browser/SignalR timers.

### R53-02, Б — editor сбрасывает failure при viewport demand
В DocumentEditorViewModel.Thumbnails.cs, SetThumbnailViewportAsync, row.Rebind затем row.Apply(retainedFrameOrNull) без failure. EditingPageThumbnail.Apply имеет default failure="" и очищает error. Далее EditorThumbnailWork.PumpAsync выбирает Frame=null && Error.Length==0 и снова вызывает ExecuteAsync.
Таким образом даже повторный одинаковый demand после завершившегося отказа допускает новый запрос той же страницы; возврат после scroll/изменение visible set также теряют отказ. Terminal/cooldown admission из ViewportThumbnailViewModel отсутствует в editor.
Это source-confirmed дефект retry admission. Самовозбуждение точно той же status-height4↔5 петли в редакторе не доказано: там другой UI status. Viewer replay не покрывает editor negative route.
Исправление: [Б53](../../tasks/agent-b-premerge-corrections-53-2026-10-12.md), persistent bounded failure identity + explicit refresh/source change и editor regression.

## Ограничения, не объявленные новыми самостоятельными premerge blockers
- Original dispatcher cause UNKNOWN_CAUSE, foreground ENVIRONMENT_BLOCKED, real domain/TIFF REAL_NOT_VERIFIED. Не требовать оригинальные документы, бесконечно воспроизводить foreground или заново начинать timeboxed расследование.
- А дважды получил DEADLINE_FAILED на48-page MainWindow/local-editor сценарии (180/210s), на A дереве без B52. Нет фазового trace;132/164 process observations включают conhost и не равны количеству decode. Не считать доказанным исходным crash или исправленным B52. После сборки совместимого пакета нужна одна узкая проверка этого воспроизводителя с фазами/конечным supervisor, не Full/soak.
- Managed/Native package/protocol-v2 components необходимо пересобрать согласованно; старые browser DTO binaries не смешивать.

## Дальше
Исправления в прежних ветках; no merge/integration writes агентам. Новые product/report SHAs → review двух блоков → coordinator merge при отсутствии других критических дефектов → scoped проверка объединённой сборки. Факсы и старый close122 paused, protected host не читать/менять. Reports не переписывать задним числом как PASS.
