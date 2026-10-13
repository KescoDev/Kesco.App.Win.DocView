# Review58 — A57/B57 перед merge
13.10.2026. Решение: **MERGE_BLOCKED** — закончить реальные стыки текущего пакета в прежних ветках. Это не отказ от принятых scoped улучшений.

## Проверенные pins
- Integration: a55042a3ef9772573205b22903626e7df3cc3571, tree 13585ed8488612c5f271adc703337badb4d358b4.
- А: 6ffa3a690ddbf732ac990e708754bde75e74577f, product b7020ad3e5bd03a4b301ba92db6c56b9d606549d, tree c67c306fd48efa757777c46c876c5b68b85f1643.
- Б: 8cd6ac462d0750148d2153eeedaf49b1cefbcebc, product 5492fb8cf341438897580a52f7d3b9c7057eda22, tree fa81a2fb912a759c7aeed106b984e2b9ce4b6126.
- Разница leaf entries относительно integration: А63, Б57; пересечений нет. Coordinator publication docs в обеих ветках byte-identical. Это означает отсутствие файловых конфликтов, но не завершённую функциональную интеграцию.
- Protected editing host: неизменный blob abf9a00dd0f61be53ee2f8530d805368d6b83e76; DatabaseAwareDeadline: 966cc3136a6c3f035500450e807e2a56a926107d. Только tree metadata, protected content не читался.

## Блокирующие замечания
### R58-01 / P1 / А — штамп: API не подключён к реальному маршруту
В А Program.cs:326–337 CreateSignaturePanel передаёт только generic PublishDocumentMutation; refreshOverlay отсутствует. MainWindow.Documents.cs:71–78 всегда вызывает editors.ReconcileAsync и copyEvents.Publish, typed SignatureOverlay ветки нет. Эти файлы Б не менял, следовательно простое объединение оставит этот маршрут прежним.
Новый Core API Б и его pixel fixture не доказывают исправление пользовательского снятия штампа в основном приложении. Подключить подтверждённый overlay-only callback/root queue/main/child/picker, не сбрасывая base thumbnails, сохранить mixed/full invalidation и dirty-editor guard. [Задание А](../../tasks/agent-a-premerge-corrections-58-2026-10-13.md). Handoff Б — основа, не законченная реализация: комментарий о picker и dirty editor надо реализовать/проверить.

### R58-02 / P1 / А+Б, физические файлы разделены — panel cursor не доведён до producers
А удалил глобальный Mouse.OverrideCursor. Новый EnterPageLoadingAsync читает CurrentPanelOwner, null route не меняет курсор. Б оставил в ElectronicFormDisplay.ShowCoreAsync вызов EnterPageLoadingAsync(surface.Dispatcher), producer hooks RoutePanel отсутствуют в его preview/thumbnail/forms/signature consumers. В частности ElectronicFormViewModel.ConsumeAsync создаётся заранее и выполняет queued работу, поэтому scope вокруг enqueue не маршрутизирует actual DB operation.
DocumentContentSurface имеет busy-based локальные индикаторы, поэтому неверно утверждать, что все курсоры отсутствуют. Однако они не заменяют ownership до реального SQL cleanup и отдельные workflow surfaces: ElectronicFormWorkflowWindow создаёт web ContentControl/Display без RegisterPanel. При отсутствии route прежний page-loading scope теперь не показывает ожидание; simple A handoff EnterPanelLoadingAsync(web) без регистрации бросит исключение.
А завершает регистрацию/освобождение всех owned visual panels и routing собственных consumers; Б — hooks в actual async producers и browser display. После main Loaded постоянный SignalR не держит wait. [Задание Б](../../tasks/agent-b-premerge-corrections-58-2026-10-13.md).

### R58-03 / P2 / Б — URL fragment разрешён builder, запрещён browser router
ElectronicFormNavigationPolicy теперь сохраняет fragment; ElectronicFormUrl57Tests включает /form#section и сравнивает только builder с legacy oracle. Неизменный BrowserCompatibilityConfiguration.EngineForDocument отвергает address.Fragment.Length != 0. Реальный ElectronicFormDisplay вызывает SelectDocumentExecutable → EngineForDocument, поэтому этот прошедший unit case не доходит до host.
Согласовать сквозной контракт с требуемым legacy поведением, проверить policy → router → protocol → native initial navigation. Не молча переносить legacy параметры из fragment в query: fragment не отправляется серверу. Не отключать origin/scheme/user-info проверки. Это source-confirmed расхождение; наличие именно такой production формы и причина SignalR incident не утверждаются.

## Принятые результаты и границы
А сообщил62/62 targeted tests,44 actual WPF checks, eager scanner/единый профиль/selection/shell/rotation/tiles реализованы scoped. Б сообщил239/239 на Managed и239/239 на Native, actual WPF/native-MSHTML fixtures, пять повторов, warm SQL0/decode0/new bitmap0, initial SQL10→8. Source changes согласуются с заявленными механизмами; реальные доменные формы/dirty-editor интеграция выше не покрыты.
Координатор изучил diff, reports, handoffs, критические callers и tree metadata; Windows/.NET runtime здесь отсутствует. Новые build/GUI/SQL tests координатором **NOT_RUN**; чужие отчёты не выданы за собственный прогон. Это scoped review, не полный аудит каждого historical пути/пиксельный GUI acceptance.
Cold PDF существенно не ускорился; устранён лишний WPF bitmap allocation при warm возврате. Native PDF XObject test failure1→4 воспроизведён Б на base9b1643a2: отдельный backlog writer/export, не новая регрессия этого пакета и не самостоятельный merge gate.
Причина исчезновения/неактивных controls реальных electronic forms остаётся UNKNOWN; local SignalR fixture не закрывает production incident. Нужен последующий пользовательский log одной согласованной сборки, без искусственного требования предоставить исходные TIFF.

## Дальше
А и Б продолжают исправления58 в своих прежних ветках с точным handoff; общий merge и новая поставка не выполнялись. Не повторять Full/soak/5-run profiling без новой причины. После scoped fixes + combined pinned validation — новый review и merge при снятии R58-01…03.
PUB-COMPOSITION-01 сохраняется: состав дистрибутива уточнять только при его публикации, не при Git push. Факсы paused; protected file и central SQL120 прежние.
