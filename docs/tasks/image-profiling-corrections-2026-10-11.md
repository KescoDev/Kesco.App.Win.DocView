# Revision41 — исправления по проверке отчётов, 11.10.2026

Поручение пользователя: подготовить агентам задания на исправления. Продолжать в текущих ветках, без merge в integration/main и без создания новых веток. Этот документ и новые START-HERE заменяют текущие назначения/ownership revision40–40.2 только в описанной области. Исторические задания не запускать заново.

## Назначения и владение

- А: codex/agent-a-native-libtiff-2026-10-10, A-IMAGE-CORRECTIONS-02. Единственный владелец причинно необходимых product/build/telemetry/resize исправлений, указанных в задании А, и относящихся к ним product tests. Не редактирует profiler roots Б.
- Б: codex/agent-b-gui-profiling-2026-10-10, B-GUI-PROFILING-CORRECTIONS-02. Владеет tools/validation/gui-profiling-01/, tests/DocView.GuiProfiling.Tests/, docs/performance/gui-profiling-01/, собственными handoff/audit roots. Product src, shared build props/targets и product tests для Б read-only.
- AGENTS.md, docs/tasks/, docs/contracts/, docs/codex-prompts/ — coordinator-owned; агенты предлагают изменения в своих handoff, не переписывают назначения друг друга.
- Обоим доступны read-only исходники и отчёты другой ветки по immutable SHA. Не merge/cherry-pick чужую ветку. Потребление готовых pinned packages и self-contained automation bundle разрешено, изменения чужих исходников — нет.
- А расширяет прежний narrow-telemetry scope только для задач print preparation, search/splitter diagnosis, resize lifecycle и доказанных bottlenecks текущего отчёта. Это не поручение общего рефакторинга приложения.

## Зафиксированная проверка

Reviewed A HEAD: 2fa7c52956b250e7e506c8f674a48172e234ccf4; product fc7334fe5e4011166d891a4f73f1ecbeea16abba.
Reviewed B HEAD: 7f8173bd3c55ba29ef6cacf31ac7bd7b6340b266; измеренный product 538610d1e42a8366bf166190b6a40bef83f10aec.
Integration остаётся ab2a1eeb1bd70571f74c5a8977672d640da7a303.

А: 91 проверки на каждый backend по сохранённым результатам; обе поставки одного source; независимого whole-GUI сравнения ещё нет. Это scoped handoff, не полная production/performance acceptance.
Б: 11 existing fixtures, 233 шага × 3. Исходы по прогонам: 220 PASS/3 TIMEOUT/10 ERROR; 222/1/10; 220/3/10. GUI wall: 407233.0924 / 303820.9591 / 365645.2893 ms; mean 358899.7802666667 ms. Это среднее неуспешных попыток, successful mean отсутствует. Арифметика всех 233 строк averages.csv проверена координатором; Windows runtime координатор не повторял.
Подготовка печати: 30 отказов DeliveryRefusalException без typed issue. ID search: 3 timeout. Оба main splitters: TIMEOUT/PASS/TIMEOUT, а не три timeout, как ошибочно сказано в prose.
Подтверждённые runner defects: legacy output path конфликтует с A BaseOutputPath; UNAVAILABLE не сбрасывает Passed; ResizeMainPanel не гарантирует восстановление через finally.
Неподтверждённые причины: нельзя объявлять print permissions/driver или UIA deadlines продуктовым зависанием без диагностики.

## Протокол измерений

Для этого correction-пакета принимаем три полных повторения, опираясь на опубликованное Б пользовательское уточнение docs/handoffs/gui-profiling-01/three-run-protocol-amendment.md. Оно заменяет пять в исторических заданиях для текущих baseline/resize/backend проверок. Не приписывать координатору получение отдельного сообщения пользователя: основание — handoff Б.
Один существующий корпус и зафиксированный маршрут; 119 = 200 страниц, существующие 1000-page TIFF/PDF включены. Новый performance corpus не создавать. Codec regression fixtures А разрешены.
Baseline и исправленная серия с разным source/runner/route показываются раздельно; сравнивать только совпадающие действия и явно указывать изменения. Для Managed против Native обязательны один product source/tree, один runner/route/corpus/options, три повтора каждого. Старый product 538610d против нового Native не является backend comparison.
Все времена/исходы сохранять. Ошибка/отказ/пропуск/timeout не равны нулю и не являются successful observation. UNKNOWN не превращать в 0%. Не складывать вложенные и параллельные длительности.
OS caches не сбрасывать, full-page cache OFF. Не обещать ускорение C libtiff заранее.

## Порядок передачи и проверки

1. Оба работают независимо: А исправляет product и проверяет причины; Б исправляет runner/report и выполняет pilot на уже имеющемся пакете.
2. Б публикует pinned self-contained runner bundle + SHA и узкий handoff диагностики А. Это промежуточная передача, работа Б продолжается.
3. А публикует final product source/tree и два воспроизводимых пакета Managed/Native, hashes/manifests/runtime identity, результаты focused correctness и telemetry contract. Обновляет свою ветку обычным push.
4. Б использует exact пакеты А без импорта исходников. Исполняет финальный одинаковый широкий GUI маршрут по три раза на каждом backend. Если А ещё работает — закончить независимые исправления и отчитаться WAITING_PINNED_PACKAGES только для зависимого сравнения; не объявлять всю задачу DONE.
5. Проверка совместимости исходного runner с новыми build props: А может собрать exact source runner Б в отдельном временном validation worktree своего pinned source, без commit/import в свою ветку и без редактирования файлов Б. Либо Б использует отдельный чистый read-only checkout exact source А и подкладывает только собственный runner. Не публиковать такой combined worktree; это validation, не merge.
6. После отчётов координатор проверяет результат и принимает отдельное решение о merge. Агентам merge/publication integration не разрешены.

Никакого общего stand lock. Каждая invocation имеет конечный timeout, независимого supervisor и cleanup только собственных PID + start time/session. При занятом пользовательском сеансе не убивать существующий DocView; runtime выполнить последовательно, пока source work продолжается. Это не меняет SingleInstance.

## Постоянные ограничения

Факсы paused. Только А вправе минимально устранить доказанную fax-зависимость, блокирующую non-fax сценарий; без fax развития/отправки/получателей. TIFF CCITT G3/G4 codec tests разрешены.
Protected DocumentEditingHostService.cs, legacy, submodules, tags, main и unrelated local/untracked/experiments сохранить; no reset/clean/force/rebase. Push только своей назначенной ветки.
SQL Server 2008 R2/server-visible SQL patterns, schema/column checks OFF, registry-first независимые DS без auto DS_buh, cache OFF, ADR0007 запрет native archive overwrite сохраняются. Не обходить fresh rights/revision ради скорости.
SingleInstance SID+SessionId+stable product обязателен, повторный запуск фокусирует существующий primary; backend/deployment path не создают новое пространство primary.
--console = GUI + observer; все данные в обычной консоли на текущем этапе без маскирования; пять пресетов, включая «Только SQL-команды». File/export/Git политики не менять, detail presets не сокращают полноту файловых событий. Нового logger/тестовой консоли не создавать.
Actual print submission, mail, scanner, production/domain writes не включать в profiler. Temporary export/reopen разрешён в owned output каталоге при сохранении источника и штатных проверок; это не разрешение overwrite архива.
Focused build/tests/GUI нужны по конкретным изменениям; не запускать общий full suite или длинный soak без обнаруженной необходимости. Evidence хранить вне TEMP, старые ошибки/серии не переписывать. Ожидаемые отказы отдельно от положительных успешных сценариев.
