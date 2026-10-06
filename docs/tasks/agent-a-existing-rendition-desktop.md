# A-DEV-02 — сохранение изображения в существующий документ и замена печатной формы

Ветка: `codex/agent-a-development`. Предыдущий срез принят [review C1](../audits/agent-a-recovery-retention-review-2026-10-06.md).
База реализации: tested `fc220bdbdcbfc083301ad6953dd1cabcd94959cc`, handoff `53ef80a1cb0c5c41227b03dce91d128136d7e2c7`.
Основной связный этап примерно на 6–8 часов; окончание определяется работающим проверенным сценарием, а не временем. Весь новый функционал/UI принадлежит А.

## 1. Контракт до кода
Прочитать AGENTS, B13 detailed plan, document-save-progress, document-save-desktop-assignment, document-save-routes-analysis, document-save-printed-replacement-assignment, document-save-catalog-owner-assignment, document-save-editing-preparation и текущий recovery contract C1.
Уточнить `docs/features/agent-a-existing-rendition-desktop-assignment.md`: legacy exact SHA/path, варианты, захват источника/назначения, состояния, владельцы, закрытие, capability gates и ожидаемые server-visible effects (в этом задании native effects не активируются).
Использовать существующий DocumentRenditionSaveViewModel, coordinator, admission, stand boundary/catalog, editor registry и journal. Не создавать второй save engine или общий журнал восстановления.

## 2. Довести вертикальный standalone сценарий
Через существующий `--demo-save` / `--demo-save-unc` root:
1. Получить действительный завершённый stand receipt; выбрать существующий документ и поддерживаемое действие с изображением по captured target, без ввода произвольного положительного ID как authority.
2. Создать законченный UI для поддерживаемого добавления rendition и замены существующей печатной формы. Источник — существующий разрешённый local import и/или готовый editing capture; не заявлять неподключённые варианты как работающие.
3. До подтверждения показать точный target/form и последствия. Первое добавление формы и повторная замена — разные случаи. Замена охватывает все прежние matching images, а не первое найденное; сохранить signed/history/rights/actor/type guards и обе MakeMain ветви.
4. Закрытие/отказ affected editors — только через существующий review и bounded group reservation. Busy/dirty/отмена не уничтожают черновик и не создают неявный discard.
5. Один submit, actual result, UI readonly recovery exact operation и существующее explicit completion при поддерживаемом partial результате. После Unknown нельзя заменить handle следующей операцией: расширить принятый C1 admission contract на новые команды.
6. После подтверждённого завершения обновить доступный stand список/просмотр из actual committed facts; не считать всю цепочку успешной по IDs, не checkpoint исходный editor автоматически.
7. Оригинальные canonical files и прежние receipts/history сохраняются. Старые изображения исчезают только из предусмотренного stand metadata представления согласно действующему протоколу. Никаких физических удалений или переноса stand IDs в native порты.

Поддерживаемая обычная image replacement — только если уже существующие capability/assignment однозначно разрешают её; иначе явно unavailable и не расширять native contract. Merge/delete документа/изображения, B14 Print/Email/export, browser и неизвестные master/file RPC не входят в этап.

## 3. Ошибки и жизненный цикл
Проверять captured destination/source revision перед эффектами и после warning; stale target, отзыв прав/подпись и занятый editor не допускают запись.
Cancel до submit, double-click, потеря ответа после publication, partial finalization, закрытие окна/root, failed cleanup и same-process reopen сохраняют точный owner/handle; recovery не повторяет файл или удаление.
Результаты subset/remainder C1 не регрессируют. Пока его P/остаток удерживаются, новые rendition/printed команды также отказывают внутри portable execution; новый вид окна не обходит gate.
Конечные deadlines, наблюдаемые команды, bounded память/owners/workers; full-page cache остаётся выключенным. SQL schema/column checks, import/reseed, server patterns и native activation запрещены.

## 4. Файловые границы
Разрешены:
- `src/DocView.Presentation.Core/DocumentSave/` — существующий rendition model, root и необходимые переносимые состояния;
- `src/DocView.Presentation.Wpf/DocumentSave/` — новый UI/partials и wiring существующего stand;
- точечные связанные save-capture partials `src/DocView.Presentation.Core/DocumentEditorViewModel/`, без постороннего редакторского redesign;
- `src/DocView.Application/DocumentSave/` и `src/DocView.Infrastructure/DocumentSave/` — только необходимые исправления уже описанных stand контрактов, без Persistence/DataAccess/native adapters;
- новые focused `tests/DocView.Tests/DocumentRenditionDesktopTests.cs`, связанные DocumentSave tests для доказанных регрессий;
- новые supervised сценарии `tools/validation/rendition-desktop/`, существующие supervisors без изменения гарантий;
- feature assignment/validation, handoff, candidate forms, progress/README/DIV по необходимости.

Все [40 файлов Б](ui-parity-initial-whitelist.json) заморожены, включая четыре MainWindow; общие styles/CommandIcons не менять ради этой задачи. Не импортировать код Б. BUI-S01–S05 остаются отдельной очередью owner work, не разрешением расширить этот этап. Нужен чужой путь — exact path/контракт/request координатору, продолжать независимую разрешённую часть.

## 5. Проверки после логики и UI
Применяется [уточнение пользователя о крупных этапах и соразмерных проверках](development-ui-ownership.md#уточнение-пользователя-06102026-2047-мск--крупные-этапы-и-соразмерные-проверки). Пункты 1–4 — один этап реализации, без отдельной полной приёмки каждого подпункта.

Focused format/verify, Release build. Meaningful regressions на captured target, unknown/recovery retention и owner lifecycle. Следующий список — покрытие рисков всего этапа, а не требование повторять каждый случай во всех GUI/backend-комбинациях:

- add rendition / first printed insert / repeated replacement;
- sole/main/secondary/multiple matching images и обе MakeMain ветви (часть комбинаций допустима в actual-worker contract tests с явной связью с GUI);
- signed/rights/type/history rejection, busy/dirty affected editors и Cancel;
- stale capture до/после review, cancel до эффектов, double-submit;
- response loss, exact readonly recovery/reopen/explicit completion без повторной публикации;
- failed cleanup и root close во время owned работы; исходные hashes, canonical history и реальные process/worker exits;
- C1 interleaving: unresolved subset или обычный save блокирует новые rendition writes; unresolved rendition блокирует остальные writes; после разрешения запись снова доступна.

GUI local и существующего marked UNC должен показать связную цепочку добавления rendition, первого добавления и повторной замены печатной формы, отмену и доступность восстановления после неизвестного результата. Проверки прав/подписей/history/MakeMain/multiple matching/stale и fault-комбинаций преимущественно выполнять в focused unit/actual-worker contract/integration tests. Выбрать GUI-переходы, которые действительно проверяют UI/wiring/ownership; связать остальные риски с конкретными тестами, без дублирования всей матрицы. Уже выполненные подходящие проверки засчитываются с их исходным SHA.

Не ослаблять bounds/assertions или выбрасывать первые failures. Один полный unfiltered SQL/save opt-in suite после завершения всего этапа; discovery/TRX сверка, zero unexplained skips/failures. 2108 — исходная база, не навязанный итог. После локального исправления — regression и связанные проверки; полный повтор только с конкретным обоснованием широкого влияния или обязательного gate. Docs-only изменения не требуют runtime-повтора.
Общий desktop/SQL fixture только последовательно с Б; свежая проверка занятости, scoped cleanup и явное освобождение в отчёте. Если занят, продолжать код/source review, не чужие процессы.

## 6. Публикация
`docs/audits/agent-a-existing-rendition-desktop-handoff.md`: exact implementation/tested/report SHA, supported/blocked routes, команды/counts, first failures, identity/ownership/source preservation и stand release. Report после последнего кода должен быть docs-only либо повторить реально затронутые проверки.
Обновить `docs/ui-handoff/agent-a-ready-forms.md` exact paths/SHA/states/scenarios/resources. Формы остаются у А до отдельной передачи; не расширять whitelist Б.
Обычный commit/push только в свою ветку, проверить remote HEAD и ждать review. Не объявлять весь B13/production/visual parity готовыми.
