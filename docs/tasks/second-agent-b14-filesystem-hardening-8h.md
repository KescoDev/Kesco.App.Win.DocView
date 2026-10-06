# Agent B — B14.03: законченный локальный disk-output, hardening и тесты

Дата: 05.10.2026. Ориентир объёма: около 8 часов самостоятельной работы.
Рабочая remote ветка: `audit/codex-agent-b-b14-output`.
Проверенный implementation HEAD B14.02:
`51a8f67ff50801bd152cf358c31a18e50c30c16e`.

## Результат, который нужен

Довести собственный B14 с уровня интерфейсов до **исполняемого, проверенного
локального filesystem slice**: реальный publisher законченных файлов,
исправленный workflow, ограниченное владение ресурсами, автоматические
Domain/Application/filesystem проверки, воспроизводимый замер большого файла
и handoff для подключения основным агентом.

По завершении тестовая композиция должна реально провести цепочку:

`OutputSelection -> OutputPlan -> finished artifact lease -> DiskOutputWorkflow -> local staged publisher -> exact receipt -> reopened file`.

Архивные права/аудит/метка и renderer остаются внешними production owners.
Байтами fixture можно проверить транспорт; нельзя объявить этим перенос
архивной метки, SQL parity или fidelity TIFF/PDF.

Это **новое расширение задания**, а не повтор B14.02. Запрет предыдущего задания
на production filesystem adapter и новые tests для этого slice снят: ниже
разрешены concrete local adapter и его тесты. Указание старого общего плана
«весь publisher/все тесты позже делает основной агент» для этих выделенных
roots заменяется настоящим заданием. UI, DB wiring и общая B14 приёмка остаются у А.

Работать до всех обязательных результатов. Не заканчивать после документации,
ещё одного набора DTO, сборки или первой успешной копии. Если получится быстрее
ориентира, выполнить расширение в конце задания; искусственно тянуть время не нужно.

## 0. Восстановление контекста и контроль границ

Прочитать перед кодом:

1. `AGENTS.md` и `docs/agent-reference/testing.md`.
2. Собственные planning/disk assignment, legacy-analysis, handoff и acceptance matrices.
3. `docs/audits/agent-b-b14-02-review-2026-10-05.md` — обязательные R1/R2.
4. Раздел B14 в `docs/migration-agent-plan.md`.
5. Read-only контракты B12/B13: `DocumentEditingOutputContracts.cs`,
   `IEditingArtifactLease`, `ProcessEditingArtifactProvider.Output.cs`,
   `ProcessDocumentSaveArtifactStore.cs`. Найти действительное определение
   lease через rg; не делать выводов по одному имени класса.

Проверить git status и свои последние коммиты. Локальная ветка из handoff
`audit/agent-b-b14-output` может отличаться от remote — не переименовывать её.
Получить новую задачу из своей remote ветки: fast-forward либо обычный merge
опубликованных coordinator/task updates именно своей origin branch, сохранив
собственную локальную работу; не затронуть чужие незакоммиченные файлы и не импортировать А.
Записать фактический starting SHA после получения этого задания. SHA commit,
содержащего задачу, определить через `git log -1 --format=%H -- docs/tasks/second-agent-b14-filesystem-hardening-8h.md`.

Код А может продолжать меняться локально и отсутствовать на GitHub.
Поэтому его новые commits не нужны для выполнения этого пакета.

## Исключительная область Agent B

Разрешены изменения только в:

- `src/DocView.Domain/DocumentOutput/`;
- `src/DocView.Application/DocumentOutput/`;
- **новый** `src/DocView.Infrastructure/DocumentOutput/`;
- **новый** `tests/DocView.Tests/DocumentOutput/`;
- `docs/features/document-output-planning/`;
- `docs/features/document-output-disk/`;
- **новый** `docs/features/document-output-filesystem/`.

Existing SDK projects уже автоматически включают новые `.cs`; Infrastructure
ссылается на Application, а DocView.Tests — на Domain через Application и на
Infrastructure. Для выделенного slice менять csproj/solution не требуется.

Read-only всё вне списка. В частности, не менять Presentation.Core/Wpf,
Program/composition root, Imaging/Worker/Contracts, существующие DocumentSave,
ProcessEditingArtifactProvider/EditingWorkerTransport, Persistence/DataAccess,
другие tests, tools, AGENTS, root README, shared DIV/реестр/общий план,
task/prompt-файлы. Новые NuGet/project references не нужны.
Не merge/rebase/cherry-pick А и не переписывать опубликованную историю.
По последнему прямому разрешению пользователя Б самостоятельно делает обычный
push своих implementation/test checkpoints и финального handoff только в
`audit/codex-agent-b-b14-output`, без отдельного подтверждения.
Правила получения coordinator updates и точный refspec:
`docs/tasks/agent-branch-workflow.md`. В чужую ветку/main не писать.

А остаётся владельцем B00–B13, визуала, подготовки точного native artifact,
SQL audit/rights/mark wiring и финальной интеграции. Новый adapter не включать
в application startup, GUI или archive production path в этом задании.
Новый тестовый composition создавать только внутри своего test root.

## Рабочие пакеты и ориентир времени

| Пакет | Ориентир | Проверяемый результат |
| --- | --- | --- |
| 1. R1/R2 и owner recovery | 1 ч | Workflow не накапливает unresolved leases и единообразно останавливается |
| 2. Технический bridge и destination lifetime | 1 ч | Законченные bytes доступны только удерживающему их owner; path остаётся Infrastructure |
| 3. Local staged publisher | 2 ч | Настоящие файлы, CopyName без overwrite race, final guard и точные receipts |
| 4. Domain/Application проверки | 1.5 ч | Выполненные сценарии planning, release, cancellation, faults и ownership |
| 5. Filesystem проверки и конкурентные гонки | 1.5 ч | Проверка содержимого, чужих файлов, staging cleanup и parallel publication |
| 6. Большой файл, regression и handoff | 1 ч | Измерения, clean diff, воспроизводимые команды и integration guide |

Время — оценка объёма, не критерий PASS. Логику этого изолированного slice сначала
закончить, затем написать/выполнить новые тесты. Для него визуал не требуется.
Промежуточный локальный commit не является стоп-условием.

## 1. Закрыть подтверждённые дефекты R1/R2

### R1: cleanup и повторное использование owner

В текущем ExecuteAsync ошибка cleanup не участвует в stop; следующие items
и следующий batch получают новые resources. Исправить полностью:

- При Cleanup Failed/TimedOut сохранить фактический Published/Unknown/refusal
  и всё равно независимо попытаться release обоих полученных leases.
- Не приобретать следующий item, пока освобождение предыдущего неизвестно.
  Оставшиеся items — полный ordered результат с NotAttempted.
- Не разрешать следующему submission на том же owner обходить unresolved cleanup.
  Нужен явный safe recovery/quarantine результат; Busy не использовать для
  сокрытия состояния, если это уже не выполняющийся batch.
- Сохранить ограниченное владение unresolved resources: максимум leases одного
  item на owner, без списка на каждый пропущенный item и без unbounded retry queue.
- Реализовать явное cleanup recovery или передать их реальному bounded owner
  через минимальный контракт. Не терять leases после возврата результата.
- Recovery только повторяет idempotent release с независимым deadline. Он не
  повторяет publication, не отменяет receipt и не удаляет опубликованный target.
- Конкурентный Recover/Execute/Dispose не должен запустить второй publish или
  освободить чужой исходный файл. Lifecycle/quarantine документировать.

Можно добавить минимально необходимые typed issue/result/API в своих roots.
Не создавать общий framework восстановления B13 и не обходить quarantine
созданием новых instance с забытыми resources.

### R2: единая остановка после нарушения протокола

ProtocolViolation в Publication.Issue сейчас может не остановить batch.
Установить единую fail-stop политику для всех protocol violations:
wrong/null preparation, чужая binding, malformed receipt, missing guard,
duplicate publication ID и отказ самого port с ProtocolViolation.

Известное отсутствие эффекта остаётся Failed; неоднозначный эффект — Unknown.
Подтверждённый Published сохраняется даже при сопутствующем нарушении.
Следующие items — NotAttempted. Обычная известная filesystem ошибка при
подтверждённом cleanup по-прежнему допускает продолжение.

Проверить семантические инварианты typed outcomes: нельзя получить вводящую
в заблуждение комбинацию Cancelled + DiskFull или скрыть guard RightsDenied
как Skipped-success. Если требуется ужесточение factory/приёмки результата,
сделать его минимально и зафиксировать совместимость контрактов.

## 2. Законченные artifacts и destination registration

До реализации записать точный adapter контракт в
`docs/features/document-output-filesystem/implementation-assignment.md`.

IDiskOutputArtifactLease намеренно не содержит byte API. Создать **узкий
Infrastructure-only bridge** к удерживаемым готовым bytes/stream/file:

- owner предоставляет только уже законченный artifact, exact preparation и длину;
- publisher удерживает исходный resource до подтверждения publication/cleanup;
- источник читается потоково; source/editor никогда не перезаписывается и не удаляется;
- отдельно определить владельца read handle, staging handle и каждого dispose;
- нельзя заново открывать произвольный UI path, терять pin/hold или читать
  другой файл после подмены descriptor;
- технические пути и bytes не появляются в Domain/Application;
- unsupported lease от другого adapter — явный отказ, а не unsafe cast/fallback;
- failed Acquire до transfer освобождает собственные ресурсы; malformed transferred
  lease остаётся обязанностью cleanup owner;
- archive admission принимается только от явно доверенного preparation owner;
  fixtures обозначены fixtures, положительный LogDownloadId не выдается за SQL proof.

Не реализовывать здесь renderer, второй artifact store B13, новый page graph,
DB audit или генерацию архивной метки. Связь с реальным B12/B13 owner описать
через маленький constructor/registration seam и интеграционный пример без
изменения его файлов. Если текущий owner не даёт нужного технического доступа,
оставить именно production bridge как named gate, но закончить publisher и
реальную test композицию на готовом private fixture.

Destination registration принадлежит Infrastructure и имеет явный lifetime:
opaque ID -> выбранный local directory. Missing/disposed registration отвергается,
активная publication удерживает registration, concurrent close не удаляет target.
Ограничить число registrations/in-flight writes/staging bytes/collision probes;
записать выбранные технические budgets и поведение при превышении.

Поддерживаемая среда обязательной приёмки: **локальная Windows filesystem** на VM.
Core API/алгоритм не зависит от WPF/WinForms. Реальный UNC/SMB, mapped remote drive,
cloud-synced filesystem и crash-durable recovery сейчас не обещать; если adapter
не может доказать необходимую capability, не принимать её молча за local support.
Remote Unknown проверить контрактными fakes, без production share.

## 3. Реальный local filesystem publisher

Реализовать IDiskOutputPublisher/IDiskOutputDestinationLease в новом
Infrastructure/DocumentOutput root. Точное имя класса выбрать по существующей
структуре. Нужен рабочий adapter, а не интерфейс с заглушкой NotImplemented.

### Publication

1. Проверить registration, exact preparation и platform filename validity.
2. Создать exclusively owned staging в destination filesystem; не создавать и
   не обрезать final target на этапе Prepare.
3. Потоково скопировать законченный artifact с bounded buffer; проверить длину,
   завершить flush/close staging прежде, чем он станет final.
4. Выбрать base.extension либо первое доступное base_copy_N.extension, начиная с 1.
5. После последнего destination/collision observation вызвать и дождаться final guard.
6. Выполнить commit с no-overwrite semantics. Race на выбранном имени не должен
   заменить чужой файл. При collision выбрать следующий кандидат в пределах
   бюджета и заново вызвать guard после новых observations.
7. Возвратить receipt фактического завершённого эффекта: operation/item/destination,
   уникальный publication ID, реальное логическое имя, exact length.
8. Cleanup удаляет только принадлежащий этой попытке staging/reservation/handle.
   Ни source, ни final, ни совпавший по имени чужой файл удалять нельзя.

Наличие файла не является успехом. Не использовать File.Exists + overwrite=true
как защиту от гонки. Не обещать атомарность batch, cross-volume или SQL+filesystem;
process-local confirmation не называть гарантией сохранности после power loss.

### Имена

AutomaticBaseName в существующем OutputNameSelection уже является platform-projected
входом. Если нужен helper такой проекции, разместить его в Infrastructure и
вызывать до построения plan. После Valid plan молча ремонтировать имя нельзя:
receipt должен соответствовать его имени и CopyName policy.

Обязательно проверить custom/automatic distinction, reserved Windows names,
invalid chars, trailing dot/space, Unicode/кириллицу, имя с уже указанным расширением,
пустое расширение, длинные имена/пути, case-insensitive collision, существующий
directory/link на candidate. Не переносить Windows restrictions в Domain.
Неподдерживаемое имя возвращает явный typed отказ; не обрезать/не нормализовать
custom input молча. Для технически неподдерживаемых long paths указать gate.

### Отмена, ошибки и исполнение

- До commit отмена = известное отсутствие completed final; staging очищается.
- После подтверждённого commit Published остаётся даже при cancelled token.
- Guard refusal/exception не допускает commit; non-cancellation refusal сохраняет
  точный issue. После collision retry нельзя переиспользовать старый Allowed.
- Locked/access denied/disk full отличать от occupied name и Unknown только по
  достоверным platform facts. Не классифицировать по строке exception.Message.
- Не помещать metadata/rename/delete calls на caller UI context. Использовать
  genuine async streams и ограниченный owned off-context механизм для unavoidable
  synchronous filesystem calls. Никаких unbounded Task.Run/fire-and-forget jobs,
  whole-file ReadAllBytes/MemoryStream/byte[], sync-over-async.
- Cancellation/deadlines кооперативны; не возвращать «остановлено», оставив
  native task писать в фоне. Все начатые jobs должны иметь владельца и завершение.
- Узкие fault/collision seams допустимы в новом root, чтобы тестировать настоящий
  adapter детерминированно. Не вводить универсальную IFileSystem архитектуру
  для всего DocView и не превращать fault simulation в default production режим.
- До подтверждения неоднозначного commit не делать auto retry/replay. Retain
  bounded reconciliation metadata по attempt/item; explicit reconciliation не
  основывать только на существовании совпавшего имени или длине файла.
- Не логировать path/filename/reason/bytes/raw exception. Safe issue и counters
  достаточно; новый logging framework не создавать.

## 4. Domain/Application тестовая фаза

После завершения всей логики slice создать новые suites только под
`tests/DocView.Tests/DocumentOutput/`, с namespace, содержащим
`DocView.Tests.DocumentOutput`. Существующие архитектурные guards не ослаблять.

Сначала сделать fixtures для настоящего OutputPlanBuilder, без reflection/internal
constructor bypass: local OriginalFile, paged snapshot, archive item, два/три items.
Не проверять только getter/свой же mapper; проверять наблюдаемое поведение.

Обязательные группы:

- Plan: empty/default/duplicate/unknown shape; независимость Download/Email/Print
  rights; mixed rights без silent partial; unavailable/stale/mismatched facts;
  current page order при Selected, out-of-range/excluded pages, immutable capture;
  bounded capacities, names/reason; сохранение Print/fragment gates.
- Workflow: ordered receipts для published/known failed/published; Unknown stop;
  busy concurrency; malformed artifact/destination; archive admission missing/
  mismatched и запрещённый synthetic admission для local.
- Guards: source/version/revision/availability/rights/exact-option support changed
  перед effect; unavailable/timedout/extra facts; refusal не скрывается.
- Cancellation: до acquire, после acquire, после destination prepare, during
  staging, перед commit, late after confirmed commit; timeout классифицируется
  отдельно от caller cancel. Cleanup не наследует уже cancelled caller token.
- R1: failed/timedout release обоих видов; второй release всё равно вызван;
  второй item и следующий batch не acquire resources; explicit recovery;
  recovery failure/repetition/concurrency; receipt первого Published сохранён.
- R2: каждый prepublication ProtocolViolation тоже останавливает; malformed
  name/ID/length receipt, duplicate publication identity, Published без guard.
  Known no-effect violation остаётся Failed, подтверждённый effect не теряется.
- Ownership: ровно определённые transfer/release, idempotent cleanup, finite
  waits, отсутствие оставшихся jobs и unobserved exceptions.

Использовать контролируемые TaskCompletionSource/barriers/counters вместо
Thread.Sleep и случайных timing assertions. Все тестовые ожидания конечны;
после timeout тест должен отменить и дождаться своих jobs, не оставить их писать.
Не считать synthetic facts доказательством production rights/SQL.

## 5. Filesystem integration и fault tests

Тесты работают с собственным unique temporary root и synthetic bytes.
Cleanup не касается иных каталогов; файлы/corpus/скриншоты в Git не добавлять.

Обязательно реально выполнить:

1. Single publish: открыть итог и сравнить полное synthetic содержимое/hash;
   source unchanged, length/name/IDs точны, staging отсутствует.
2. Batch/same names: base, copy_1, copy_2; существующие bytes не меняются.
3. Occupied base + copy_1: результат copy_2; также занят directory/case variant.
4. Конкурентные независимые workflows в один directory с одинаковым base:
   каждый результат соответствует своим bytes; ни потери, ни overwrite,
   ни двух receipts одного completed файла. Проверить guard при race retry.
5. Детерминированная collision между probe/guard/commit через узкий seam.
6. Revoked guard после подготовки staging и между повторными collisions:
   нет final; чужой candidate не изменён, собственный staging очищен.
7. Cancellation во время copy и непосредственно до commit; late cancel после
   успешного rename; source/final ownership сохраняется.
8. Short/extra source bytes, read failure, mid-copy write failure,
   disk-full/access-denied/locked classifications через корректные fault seams.
   Реальный disk-full не создавать заполнением диска VM.
9. Disposed/missing destination, directory loss, invalid platform name,
   unsupported artifact type; нет misleading Published.
10. Cleanup failure/recovery через настоящий adapter seam: итоговый receipt
    неизменен, не удалён final/source, unresolved state ограничен.
11. Unexpected commit fault/acknowledgement loss через contract fake: Unknown,
    stop, никаких automatic retries. Это simulation, не UNC integration PASS.

Зафиксировать, какие OS faults исполнены реально, а какие injected. Если конкретный
Windows test объективно нельзя выполнить на текущем стенде, дать точный BLOCKED
и воспроизводимую команду; не скрывать его global SKIP/PASS.

## 6. Большой файл, measurements и финальная проверка

Создать reproducible performance scenario в своём test root, отделённый category
от быстрого regression. Synthetic fixture генерируется/читается chunk-wise.
Основной замер — минимум 512 MiB; при разумном запасе VM дополнительно 1 GiB.
Размер, buffer budget, OS/filesystem, конфигурация Release и elapsed фиксируются.

Сравнить два размера, например 32 MiB и 512 MiB:
throughput, peak managed/process memory, allocation и staging/resource counters.
Не выдавать GC.GetTotalMemory за единственный peak показатель. Проверка должна
показать отсутствие буфера пропорционально размеру файла, а не заявить это по
отсутствию ReadAllBytes в одном классе. Hash/reopen выполняются потоково.
Измерить cancellation cleanup и concurrent collision run. Не выставлять flaky
абсолютный throughput threshold, зависящий от диска VM; записать фактические numbers.

Focused format/verify — только собственные изменённые `.cs`. Затем:

```powershell
dotnet build src/DocView.Domain/DocView.Domain.csproj -c Release --no-restore -v:q
dotnet build src/DocView.Application/DocView.Application.csproj -c Release --no-restore -v:q
dotnet build src/DocView.Infrastructure/DocView.Infrastructure.csproj -c Release --no-restore -v:q
dotnet build 'Архив документов.sln' -c Release --no-restore -m:1 -v:q
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~DocView.Tests.DocumentOutput&Category!=Performance' -v:q
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~ArchitectureTests|FullyQualifiedName~MvvmTests|FullyQualifiedName~DocumentEditingStateTests|FullyQualifiedName~DocumentEditingSessionTests|FullyQualifiedName~EditorDisplayGeometryTests' -v:q
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --no-restore --filter 'FullyQualifiedName~DocView.Tests.DocumentOutput&Category=Performance' -v:q
git diff --check
```

Назначить Performance trait, чтобы приведённые filters действительно разделяли
suites. Зафиксировать число discovered/executed/PASS/FAIL/SKIP; zero tests не PASS.
Обычный restore допустим при реальной необходимости, без schema/column hooks.
Не запускать production SQL, real GUI/mail/print/scanner или весь SQL stand suite.

## Документы и критерий завершения

Создать/заполнить в `docs/features/document-output-filesystem/`:

- `implementation-assignment.md` — контракт до кода и окончательные budgets;
- `validation.md` — case -> test/команда -> actual result -> real/injected/blocked;
- `performance.md` — reproducer, числа и пределы замеров;
- `integration-guide.md` — минимальные API/examples для А, lifecycle, platform
  gates, production preparation/facts/audit requirements, совместимость B14.01/02;
- `decision-candidates.md` — изменения против legacy для будущего единственного DIV;
- `handoff.md` — starting/final SHA, commits, files, R1/R2 dispositions,
  public API changes, verification и оставшиеся production gates.

В существующих planning/disk matrices отметить фактически закрытые cases со
ссылками на тесты. Их historical baseline/handoff не переписывать так, будто
новые тесты существовали при B14.02. Feature README обновить по итоговой API.

Общий DIV остаётся у А. Здесь production UI не подключается; рекомендуемые
изменения against legacy фиксировать как candidates, не второй DIV registry.
До будущего wiring А переносит решения в единственный общий DIV. Server-visible
LogDownload до marked output, его поля/порядок и local no-audit не менять.

Работа завершена, когда R1/R2 имеют regression evidence, concrete publisher
реально выпускает/reopens файлы, meaningful новые suites выполнены, resource
bounds/collision/cancel/cleanup проверены, большой файл измерен, а diff находится
только в разрешённых roots. Build или количество тестов отдельно не доказывают
паритет. BLOCKED внешней production интеграции не мешает выполнить local slice.

Собственные локальные коммиты разделить на hardening, adapter, tests/measurements
и handoff. После проверенных checkpoints делать обычный push в свою назначенную
remote branch. Финальные implementation/test commits и handoff обязательно
опубликовать. В итоговом сообщении передать точный SHA опубликованного HEAD,
список commits, путь handoff и фактические results; проверить remote SHA.
Перед передачей показать `git status --short --branch`, `git diff --check` и
`git diff --name-only <actual-starting-SHA>...HEAD`. Итоговый список сверить
с whitelist; постороннее форматирование удалить только из собственных изменений.

## Если основной пакет выполнен раньше ориентира

В тех же roots закончить наиболее полезные оставшиеся проверки:

- таблица переходов normal/quarantined/recovering/closed и adversarial concurrent
  Execute/Recover/Close, включая reuse owner после успешного recovery;
- повторяющиеся отмены/cleanup failures с доказательством ограниченного числа
  retained registrations, handles и staging, без накопления между batches;
- более широкий deterministic property-style corpus имен/receipt strings:
  Unicode, unusual extension, `_copy_0`, leading zero, negative/overflow N,
  чужой basename/destination/operation ID; без новой test dependency;
- повторный multi-writer stress и cross-platform path-policy contract cases,
  честно отделяя portable unit tests от фактического OS execution.

Не переходить к B15/B16 и не брать файлы А, чтобы заполнить время. После полного
пакета и handoff остановиться; новые production интеграции требуют следующего задания.
