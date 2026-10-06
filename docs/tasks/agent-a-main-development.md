# A-DEV-01 — основная разработка: B13 сохранение части и остаток

Ветка `codex/agent-a-development`. Исходный checkpoint `0e0ffd32f6b63f23e505dedcd62bccdb3afbdf64`.
Обязательные границы: [ownership](development-ui-ownership.md), [reserved UI files Б](ui-parity-initial-whitelist.json).
А отвечает за основную разработку и ВСЁ новое UI. В этом цикле завершить один связный B13 desktop slice; не останавливаться после одной документации/интерфейсов. Ориентир 6–8 часов, критерий завершения — работающий проверенный сценарий, не истечение времени.

## 1. Подготовка
Прочитать AGENTS, migration-progress, B13 plan; document-save-subset-assignment.md, document-save-desktop-assignment.md, document-save-runtime-assignment.md, document-save-completion-continuation-assignment.md и document-save-editing-preparation.md, document-save-progress и актуальные recovery/borrow handoffs.
Проверить финальный MERGE-VAL-01 review и baseline. Старую проверку не повторять вместо реализации.
Сопоставить существующие DocumentSaveRemainderViewModel / DocumentSaveRemainders / DocumentDetachedCopy / stand runtime с legacy SavePart/остаток/копия. Перед кодом уточнить feature assignment в `docs/features/agent-a-b13-subset-desktop-assignment.md`: состояния, источники, владельцы и закрытие, источники legacy с SHA/path, открытые native gates.

## 2. Рабочий вертикальный сценарий
Довести **поддерживаемый standalone save/editing стенд** до UI-пути:
- открытый редактируемый многостраничный документ → выбор непустого proper subset страниц → существующая подготовка selected/remainder → сохранение выбранного;
- показывать точный результат первого save; не объявлять весь сценарий завершённым при partial/unknown;
- после подтверждения первого save — существующие доступные действия с остатком: сохранить, не сохранять/явно discard, открыть отдельную копию; доступность строго по текущим capability и ownership;
- связать уже реализованную stand second-save/recovery логику там, где она доступна. Native Save-to-original остаётся недоступен, если исходный protocol не доказан. Никаких догадок по положительным ID;
- открытая копия получает свой действительный owner/lease; закрытие исходного окна не уничтожает её bytes. Сохранять ограничения числа owners/размера/конкуренции и ленивый preview.
Разработка новых view/controls/state и их функциональных связей — твоя. Legacy-композицию учитывать сразу; Б не должен потом достраивать отсутствующую логику.
Не включать в этот цикл новый merge/delete документа, production B14/Email/Print, browser packaging или неописанный native SQL путь.

## 3. Инварианты и ошибки
Использовать существующие coordinator, encoded artifact ownership, journal/proof и queue. Не создавать второй save engine/private store.
Первый подтверждённый save не повторяется при retry продолжения. Один double-click — одна операция; отмена не превращает подтверждённый эффект в NotStarted.
Unknown/partial/failed release сохраняют владельца и точный recovery handle; только доказанный Completed/Aborted либо разрешённый pre-admission reject допускает соответствующее освобождение.
Два результата selected/remainder сохраняют порядок страниц и аннотаций; не resurrect excluded pages. Не читать весь файл в RAM.
Cancel/X/Escape, закрытие root/редактора/копии в ходе подготовки или второго save: конечное наблюдаемое завершение, без detached task/orphan worker; отказ закрытия при неопределённом владении — явный.
Локальный/UNC только через уже разрешённый stand boundary. Не менять схему/серверные access patterns; SQL2008R2 остаётся отдельным runtime gate.

## 4. Whitelist текущего slice
- `src/DocView.Presentation.Core/DocumentSave/`, новые/связанные save partials в DocumentEditorViewModel при необходимости;
- `src/DocView.Presentation.Wpf/DocumentSave/`, связанные `DocumentEditor/` (view/runtime wiring), точечный `Program.cs` только для существующего stand entry;
- `src/DocView.Application/DocumentSave/`, `src/DocView.Infrastructure/DocumentSave/` только минимальные исправления, необходимые этому уже описанному поддерживаемому сценарию;
- новые focused `tests/DocView.Tests/DocumentSaveSubsetDesktopTests.cs`, существующие DocumentSave*Tests при необходимости; `tools/validation/subset-desktop/` для supervised GUI; существующие общие инструменты использовать без ослабления;
- указанный feature assignment, validation/handoff, source-layout/README/progress/единый DIV по необходимости.
Любой файл из whitelist Б запрещён. Не менять общие controls/style или MainWindow ради косметики. Если нужна новая функциональная точка в чужом reserved file — остановить только эту часть, записать контракт запроса координатору; не обходить reservation.

## 5. Проверки
После логики и UI выполнить focused форматирование, Release build, targeted tests и supervised GUI local + existing UNC stand.
Матрица: порядок/состав страниц; пустой/all-page/некорректный range; double-submit; cancel до эффектов; unknown после первого и второго submit; read-only reopen recovery; явный discard; open-copy и независимое закрытие; отказ disposal/повтор cleanup; root close во время prompt/encode/save; отсутствие orphan workers и сохранность source/fixture.
Использовать действительный native worker для поддерживаемых save paths, не подменять экранными fake-результатами. Добавить meaningful portable ownership tests, где нового GUI недостаточно.
В конце один полный unfiltered suite с документированными SQL/save opt-ins (без схемы/import), нулевыми failure/skip и фактической сверкой discovery. Текущая база 2068 cases — ориентир для сверки, не фиксированный новый итог.
Сохранить первые failures, точный tested SHA, команды, counts, screenshot checkpoints и cleanup receipts. На общем стенде согласовать последовательное использование с Б через published handoff, без отправки внешних сообщений.

## 6. Handoff
`docs/audits/agent-a-main-development-handoff.md`: task A-DEV-01, точные SHA, done/blocked, проверки, remaining production gates; не закрывать весь B13 по одному slice.
`docs/ui-handoff/agent-a-ready-forms.md`: законченные новые окна + exact paths/SHA, сценарии/состояния, ограничения, resources. Это **кандидаты** для следующего B batch, не самовольное расширение его whitelist.
Commit и обычный push в `codex/agent-a-development`, проверить remote SHA. После handoff ждать review/исправлений/следующего задания. Если найден дефект принятой базы — сначала узкое исправление и регрессия, не маскировать его новым функционалом.

## Уточнение координатора 06.10.2026: резерв главного окна

Текущая функциональная задача A-DEV-01 сохраняется. По поручению пользователя Б приоритетно приводит готовую компоновку главного окна к legacy: [SHELL-задание](agent-b-main-window-legacy-ui.md). Не менять четыре MainWindow-файла из обновлённого [whitelist Б](ui-parity-initial-whitelist.json), даже для функционального wiring, до явной передачи координатором. Новые функции/UI продолжаются в твоём разрешённом scope. Если необходима точка входа в reserved file — описать exact path, необходимую правку/контракт и blocker; остальную работу продолжить. Это изменение границ, не приёмка твоего нового handoff и не разрешение нового этапа.

## Review координатора 06.10.2026 — CHANGES_REQUESTED

Handoff `a1a5f004` проверен; A-DEV-01 пока не принят. Текущая очередь: [A-DEV-01-C1 — удержание recovery handle](agent-a-subset-recovery-retention-corrections.md), finding ADEV-R1 в [review](../audits/agent-a-main-development-review-2026-10-06.md). Сначала исправления и регрессия, затем новый handoff/review. Следующий функциональный этап и передача новых форм Б не разрешены.
