# Задание второму агенту: B14.02 — безопасный вывод на диск

> Этап завершён на `51a8f67ff50801bd152cf358c31a18e50c30c16e`.
> Продолжение: [B14.03 filesystem/hardening/tests](second-agent-b14-filesystem-hardening-8h.md).
> Новое задание расширяет область на adapter/tests. По последнему разрешению
> исполнитель публикует implementation/handoff обычным push в свою ветку:
> [agent-branch-workflow.md](agent-branch-workflow.md).

Дата: 05.10.2026.

B14.01 завершён и передан через
`docs/features/document-output-planning/handoff.md`. Следующий независимый срез
для Agent B — **контракт и Application-workflow сохранения результата на диск**.
Это продолжение B14, но не интеграция с legacy UI и не реализация Email/Print.

Основной агент продолжает свою область и остаётся владельцем общей интеграции
B13/B14, Presentation, DB wiring, общего плана/реестра и финальной тестовой фазы.

## Рабочая ветка и исходная точка

Remote branch:

`audit/codex-agent-b-b14-output`

Текущий подтверждённый HEAD после B14.01:

`5fdb0bc076e51ffc20f9fc44497c72621af55b3e`

Продолжать работу от этого состояния. Перед кодом:

1. Прочитать `AGENTS.md`.
2. Прочитать:
   - `docs/tasks/second-agent-b14-output-planning.md`;
   - `docs/features/document-output-planning/handoff.md`;
   - `docs/features/document-output-planning/decision-candidates.md`;
   - `docs/features/document-output-planning/acceptance-matrix.md`;
   - раздел B14 в `docs/migration-agent-plan.md`.
3. Проверить `git status` и не затрагивать чужую незакоммиченную работу.
4. Не merge/rebase/cherry-pick работу Agent A без отдельного задания.

## Цель B14.02

Спроектировать и реализовать source-backed Domain/Application слой для
**сохранения уже подготовленного output на диск** так, чтобы будущий platform/
filesystem adapter мог безопасно выполнить фактическую публикацию.

Срез должен закрыть контракт между валидным `OutputPlan` и файловым publisher,
но **не должен**:

- читать/рендерить TIFF/PDF;
- владеть imaging pipeline;
- выполнять WinForms/WPF UI;
- обращаться к SQL;
- писать LogDownload;
- отправлять Email;
- печатать;
- вызывать UDC/PDF24;
- напрямую использовать private B13 coordinators;
- реализовывать production filesystem adapter.

Итоговая схема ответственности:

`OutputPlan -> DiskOutputRequest/Preparation -> publisher port -> typed receipt`

Фактический writer/publisher и UI wiring позже подключает основной агент.

## Разрешённая область файлов

Agent B может создавать/изменять только:

1. `src/DocView.Domain/DocumentOutput/`
2. `src/DocView.Application/DocumentOutput/`
3. новый каталог `docs/features/document-output-disk/`

Не изменять:

- Presentation / WinForms / WPF;
- Infrastructure / Persistence / DataAccess;
- Imaging;
- B13 DocumentSave и его coordinators;
- solution/project/props/targets;
- tests;
- tools;
- `AGENTS.md`;
- общий `README.md`;
- `docs/migration-agent-plan.md`;
- `docs/migration-progress.csv`;
- `docs/legacy-divergences.md`;
- существующие task/prompt-файлы.

Если для реализации требуется выход за эти границы — остановить именно эту часть,
записать blocker в handoff и продолжить независимые пункты.

## 1. Source-backed анализ legacy disk-output

До кода проследить реальные legacy-цепочки сохранения на диск. Обязательно
исследовать через `docView_old` и `rg`:

- `CreateDownloadControl`;
- `DocControl.SaveToFile`;
- `SendDocumentsFromArchiveDialog` и extensions;
- обработчики Download/SavePart/SaveSelected;
- построение имени и расширения;
- несколько изображений одного документа;
- overwrite / skip / cancel;
- генерацию `_copy_N` или иной collision-семантики;
- временный файл/каталог, move/copy/replace;
- locked target, disk-full, access denied;
- cancellation;
- частично завершённый batch;
- порядок `LogDownload` относительно фактической выдачи.

Для каждого правила указать точный source path/method и отличить:

- подтверждённое legacy-поведение;
- platform-specific поведение;
- потенциальное улучшение, требующее DIV;
- неизвестное/непроверенное.

Результат:

`docs/features/document-output-disk/legacy-analysis.md`

До реализации также создать:

`docs/features/document-output-disk/implementation-assignment.md`

где зафиксировать выбранные контракты и границы.

## 2. Контракты Domain/Application

Переиспользовать существующие B14.01 типы. Не создавать второй OutputPlan,
page graph, codec model или rights model.

Нужно определить минимальные типы для disk-output. Имена можно скорректировать
после проверки существующего кода, но ответственность должна включать:

- запрос сохранения валидного `OutputPlan`;
- выбранную destination capability/идентичность без помещения filesystem API в Domain;
- logical output name отдельно от platform path;
- collision intent;
- один item и batch;
- typed result/receipt;
- явные состояния success / skipped / cancelled / failed и, только если реально
  необходимо по контракту, unknown;
- точное соответствие receipt фактически опубликованным элементам.

Не считать наличие Valid `OutputPlan` разрешением на выпуск. Контракт должен явно
оставлять перед publication повторную проверку актуальности source/rights.

### Collision policy

Не выдумывать новую семантику. После анализа legacy отдельно представить
подтверждённые варианты, например replace/skip/cancel/copy-name, только если они
реально существуют.

Если `_copy_N` зависит от текущего состояния каталога, Domain не должен
самостоятельно опрашивать filesystem. Требуемое наблюдение приходит через порт/
completed facts либо остаётся ответственностью publisher.

Platform-specific rules Windows — reserved names, case folding, trailing dot/space,
MAX_PATH/long path, invalid chars — не объявлять бизнес-правилами Domain.

## 3. Двухфазная публикация

Application-контракт должен позволять безопасную реализацию:

1. подготовить законченный output artifact;
2. проверить destination/collision decision;
3. опубликовать только законченный artifact;
4. вернуть typed receipt;
5. корректно освободить временный artifact независимо от исхода.

Не буферизовать весь документ в памяти.

Не обещать атомарность:

- между несколькими файлами batch;
- между разными томами;
- между filesystem и SQL audit.

Если legacy делает менее безопасно, зафиксировать это как candidate для общего DIV,
но не менять общий DIV-файл.

Не реализовывать реальный filesystem I/O в этом срезе. Нужен узкий порт, достаточный
для будущего Windows/cross-platform adapter и тестового fake.

## 4. Cancellation, deadlines и ownership

Соблюдать проектные правила:

- cancellation до publication и в поддерживаемых точках;
- не превращать уже подтверждённый publish в ложный Cancelled;
- никаких `Task.Run` для синхронного CPU-кода;
- async только там, где порт действительно асинхронный;
- finite deadline принадлежит вызывающему workflow/adapter;
- ownership временного artifact должен быть однозначным;
- dispose/cleanup должен быть идемпотентным и не удалять уже опубликованный target;
- raw exception/path/user-entered filename не писать в telemetry.

Если filesystem operation имеет неустранимый ambiguous outcome, документировать
условия. Не вводить Unknown просто «на всякий случай».

## 5. Audit boundary

Legacy `LogDownload` исследовать подробно, но SQL/DB port в B14.02 не реализовывать.

В документации зафиксировать:

- когда legacy пишет audit относительно фактического файла;
- что произойдёт при audit success + publish fail;
- что произойдёт при publish success + audit fail;
- какие ID нужны будущему audit adapter;
- какое поведение является parity, а какое потребует DIV.

Application receipt не должен ложно утверждать DB-аудит, если его не выполнял.

## 6. Decision candidates

Все обнаруженные спорные решения записывать только в:

`docs/features/document-output-disk/decision-candidates.md`

Это не второй DIV registry. Общий
`docs/legacy-divergences.md` не менять.

Минимально проверить кандидаты:

- legacy audit-before-output;
- overwrite без безопасной publication;
- Windows-only filename semantics;
- различия collision policy для одного файла и batch;
- поведение partial batch;
- возможность cancel после начала publication.

## 7. Acceptance matrix вместо новых тестов

До общей B14 test phase новые тестовые файлы не добавлять.

Создать:

`docs/features/document-output-disk/acceptance-matrix.md`

Обязательные случаи:

- один файл success;
- несколько файлов;
- same logical names;
- existing target;
- replace / skip / cancel;
- locked target;
- access denied;
- disk full;
- cancellation до prepare;
- cancellation после prepare, до publish;
- failure одного элемента batch;
- cleanup temporary artifact;
- source/rights stale непосредственно перед release;
- огромный документ без whole-file UI buffering;
- audit/publish split-brain как интеграционный будущий case;
- повторное открытие опубликованного результата как будущая fidelity-проверка.

Для каждого указать expected outcome, будущий уровень теста и legacy evidence.

## 8. Проверки реализации

Разрешены:

- focused `dotnet format` только по своим новым/изменённым .cs;
- build Domain/Application;
- Release build solution;
- существующие architecture/MVVM regressions.

Не запускать production SQL, реальный disk publication через legacy, GUI automation,
Email, Print/UDC или тяжёлые worker/profiling сценарии.

Ожидаемые команды:

```powershell
dotnet build src/DocView.Domain/DocView.Domain.csproj -c Release --no-restore -v:q
dotnet build src/DocView.Application/DocView.Application.csproj -c Release --no-restore -v:q
dotnet build 'Архив документов.sln' -c Release --no-restore -m:1 -v:q
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~MvvmTests' -v:q
git diff --check
```

Если обычный restore объективно нужен, допустим обычный restore без schema hooks.

## 9. Handoff

В конце создать:

`docs/features/document-output-disk/handoff.md`

Указать:

- starting SHA и final HEAD;
- свои commits;
- изменённые файлы;
- новые public contracts;
- подтверждённую legacy semantics;
- что осталось platform adapter / Agent A;
- blockers;
- decision candidates;
- build/regression результаты;
- границы непроверенного;
- рекомендации по подключению к существующему B12/B13 artifact ownership без
  прямой зависимости Domain/Application от private coordinators.

Перед передачей:

```powershell
git status --short --branch
git diff --name-only 5fdb0bc076e51ffc20f9fc44497c72621af55b3e...HEAD
git diff --check
```

Diff должен находиться только в трёх разрешённых roots.

## Стоп-условие

После handoff остановиться.

Не переходить самостоятельно к:

- legacy UI wiring;
- production filesystem adapter;
- DB audit implementation;
- B15 Email/EWS;
- B16 Print/UDC;
- merge в ветку основного агента.

Следующее расширение области — только отдельным заданием.
