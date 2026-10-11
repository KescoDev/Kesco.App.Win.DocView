# A-POSTMERGE-CONSOLE-FILTERS-01 — итог агента А

В `codex/docview-rewrite` реализована одна модель live/readback фильтров с отдельными
осями источника, важности и представления. Код: `48a469fa1333c1a208b86949c708fcdd099f924b`,
tree `26e1ccd27908d6dae2c2ffcfe5083c98c7654be0`. Baseline проверен отдельно до
feature: [merge-validation](merge-validation.md). Самостоятельная часть назначения
завершена; scoped runtime подтверждён. Итоговую приёмку выполняет координатор.

## Что изменено

- Единый экран F: атомарный черновик Enter/Esc, семь немедленных наборов,
  AND между условиями и OR внутри подключения/компонента/DS, явный полный сброс.
  Ошибки доступны во всех четырёх форматах; F5 сохраняет выбранные уточнения.
- SQL/важность/фактическое подключение/строгое `>N` клиентское время/SQL-подстрока,
  общий поиск, OperationId, границы времени и состояние выполнения работают вместе.
  Typed Error/Timeout учитываются даже при низком logger level; обычная Cancelled
  остаётся Information. SQL включает1095 failed-open диагностику без выдуманных
  CommandId/текста/времени. Исходный failure и количество событий не скрываются.
- Connection identity захватывается из фактической конфигурации до provider
  password redaction; DS и effective provider defaults/auth/options участвуют в
  нормализации. БД не открывается ради identity. SQL/транзакции/provider options,
  registry и Persist Security Info не изменены. Raw показывается только в обычной
  консоли; protected file/export/settings сохраняют границы CONSOLE-RAW-01.
- Клиентский SQL stopwatch привязан к dispatch/bind; active elapsed использует QPC,
  frozen snapshot не увеличивает время, readback не реконструирует чужие часы.
  Terminal observation вытесняет start; параллельные CommandId не сворачиваются.
  Это клиентское измерение, не server CPU. Неинструментированные метрики неизвестны.
- Version2 per-user settings с миграцией старого состояния, безопасными selectors,
  порогами и именованными наборами. SQL/connection/global/component поиски живут
  только в сессии. Сохранение атомарно; повреждённые/будущие settings не роняют UI.
- Счётчики условий/формата/свёртки/lifecycle/history отделены от collector/file loss.
  Пауза замораживает экран, сбор и полный Trace..Critical JSONL продолжаются.
  Бounded capture limits8192/12000 и truncation явно обозначены; нет raw sidecar.
- Устранён actual terminal startup defect: скрытая унаследованная консоль при
  CREATE_NO_WINDOW могла мешать AllocConsole. Только observer отделяется и
  привязывается к своим CONIN$/CONOUT$; GUI и borrowed terminal не затрагиваются.

Пользовательская [инструкция и примеры](../../features/management-console/filters.md),
[logging](../../logging.md), решение DIV170 опубликованы вместе с кодом.

## Проверки и evidence

Точные receipts/hash/source-file pins и TRX counters: [report.json](report.json).

- Managed и Native WPF Release сборки финального source commit: PASS.
- 45 focused management/filter/close tests: PASS,0 SKIP. Проверены уровни,
  typed outcomes, strict boundary500/500.1, missing duration, active→terminal,
  freeze, parallel IDs, SQL-only search, Unicode/long input, компонентные OR,
  OperationId/time AND, live/readback available metadata, quick/reset/draft,
  normalized connection identity, settings migration/null/malformed inputs,
  typed metadata при большом SQL и отсутствие raw в protected file/export.
- Дополнительные10 actual SqlClient producer tests: PASS на owned loopback pre-login
  rejection endpoint. Проверены8 adapter routes, однократная диагностика и
  pre-cancel без connect. Реальный SQL/DS_buh не использован, writes=0.
- Actual Windows TUI:13 PASS. Проверены семь quick sets, all-errors, точное
  SQL+Error+connection+>500+text пересечение, raw console details, named safe save,
  настоящий native Save dialog и filtered protected JSON, Escape draft/prompt,
  narrow46×18 resize, pause/filter/resume, безопасные settings, normal observer
  exit при живом resident, полный controlled JSONL при фильтрах/паузе/закрытии.
- Actual публичный `--console` с настоящим GUI:11 PASS. Один GUI/отдельный observer,
  repeated plain/console SingleInstance, Esc/Ctrl+C/window-close observer-only,
  F1..F5 и pause, GUI operations после exit, нормальный drain, disconnect и fatal
  startup с finite independent cleanup. Финальные повторы используют сборки commit48a469fa.
- Бounded overhead:4096 SQL событий,50 observer-only проекций,359 совпавших строк,
  SQL queries=0. Финальное среднее5.670458 мс, allocated bytes30730440 за50 проекций;
  предыдущий такой же прогон дал4.87537 мс, это обычная вариация стенда. В ходе работы
  allocations уменьшены с138877248 до30730440 bytes/50 проекций за счёт
  cached identity/component keys; это локальный focused замер, не TIFF/backend benchmark.

Все финальные успешные invocation завершились нормально: owned process tree/pipe
drain подтверждены, forced cleanup=false, уникальные Local mutex освобождены.
Общего stand lock, foreign cleanup, registry/SQL/schema writes и новой публикации нет.

## Сохранённые неуспешные попытки и ограничения

Отрицательные receipts не удалены и не переименованы в PASS: первоначальные
observer early exits/AllocConsole failure, ожидание stale navigation snapshot,
finite timeouts и owned cleanup; диагностический helper исправлен readiness и
повторной проверкой текущего состояния. Две ошибочно перекрытые сборки получили
CS2012/MSB3021 из-за собственных активных процессов; повторные сборки после drain
успешны. Слишком узкий тестовый filter сначала выбрал только1 тест: это не45-test
acceptance, правильный filter затем проверил все45. После успешного pinned TUI
внешняя shell-проверка stale LASTEXITCODE ошибочно остановила следующую команду;
receipt TUI остаётся PASS, публичный console прогон запущен отдельно.

Синтетический TUI producer использует реальные typed logger/pipe/console/export
границы без registry/SQL. Identity проверена без реального успешного production
SQL dispatch; loopback producer checks подтверждают failure-path parity. Protected
readback не восстанавливает отсутствующий raw payload. Бounded capture и history
лимиты сохраняются, потерю данных не выдаём за фильтрацию.

Оставшиеся внешние/отложенные gates:

1. B45-CLOSE-122 — причина исходных2 TIMEOUT не установлена;
   `DEFERRED_BY_USER_TIMEBOX`, конкретный следующий шаг в отдельном close report.
2.119 archive export — нет права выгрузки у текущего principal;37315 SQL fixture
   недоступен. Права/данные не подменены синтетическим PASS.
3. Full3×backend/performance campaign, production/domain/device acceptance остаются
   открытыми в исходном назначении Б; А не выполняет их вместо остановленного Б.

Protected host file и оба чужих untracked эксперимента сохранены; fax paused,
cache default OFF/schema checks OFF. Frozen revision45 публикации не пересобраны.
