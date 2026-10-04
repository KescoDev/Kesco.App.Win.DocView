# B12 — событийная загрузка области редактора

Дополнение [редактора](document-editing-assignment.md) до реализации.
Legacy `DocumentImageEditorControl` связывает current page, Scroll/Paint,
ListViewWithScrollEvent и timers с синхронными bitmap loads. Переносятся только
видимая текущая страница, metadata выбранной страницы и видимые миниатюры;
viewport adapter не переносит timers/DoEvents, bitmap collections или eager loads.

## Контракт логики до WPF

`EditorViewportLoadCoordinator` в Presentation.Core заимствует один editor и
вызывается на его serialized presentation context. Resize/scroll/activate и
PropertyChanged — bounded producers одной capacity-1 latest-wakeup очереди.
Один owned consumer наблюдает lazy active-page annotation inspection, затем
bounded active frame, затем не более 32 видимых thumbnails. Постоянных timers,
fire-and-forget events и параллельного native decode здесь нет; Application
сохраняет собственные permissions/revision/deadline/worker admission guards.

Input содержит bounded max dimensions и только realized stable page IDs.
Размеры ограничены protocol dimension/pixel caps; неизвестные ID не вырезаются
молча. Отсутствующая/замороженная/закрытая/сменившая revision область ничего не
публикует. Capture проверяет immediate owner publication до delayed UI projection.
Scope change/новая пользовательская команда/close отменяют obsolete work;
pending demand остаётся для завершения busy phase. Hydration advances graph
revision without dirty и будит следующий captured demand, не вызывает loop.

Separate frame/thumbnail attempt keys используют revision/filter/dimensions/
viewport IDs. Scroll при прежнем frame key не требует повторного full-page decode
и не отменяет ещё нужный active decode; thumbnail replacement отменяет obsolete
thumbnail batch. Frame request имеет приоритет над старой thumbnail batch.
Render/loading/error notifications не являются новыми запросами; ошибка ждёт
explicit refresh/input change, без unbounded automatic retry.

View публикует demand только от реальных viewport events и ожидает DisposeAsync
coordinator **до** editor disposal. Consumer/error/cancellation tasks всегда
наблюдаются. Safe status/logging используют operation kind и exception type,
никогда содержимое заметки/страницы/path. Displayed frame и viewport rows не
становятся общим full-page cache; его default OFF не изменяется.

## Сопутствующая правка command notifications

`DocumentEditorViewModel.Command` сейчас вызывает Changed в своём finally ещё
до `AsyncUiCommand.IsRunning=false`. Другие кнопки/CanEdit могут не получить
финальное уведомление. Подписать parent на command PropertyChanged, публиковать
общий Changed после actual start/completion и отписаться при owner teardown.
Нет global CommandManager/timer. UI busy transitions пробуждают только pending
viewport demand; собственная annotation hydration не отменяет себя.

## Приёмка после полной B12 логики/visual

Single consumer/one pending wake, metadata-before-frame, hydration revision,
busy→ready wake, command peer availability, late source revoke/projection,
scroll storm/resize/reorder/delete/filter, frame reuse on scroll with cache OFF,
failure without retry spin, cancel and owned disposal; finite GUI loading/scroll/
switch notes/close during decode under independent supervisor. Native call counts
и response latency требуют измерений; compile/existing tests не доказывают их.

## Промежуточный статус 04.10.2026

Coordinator, cancellable lazy inspection и actual command-completion notifications
реализованы. Frame/thumbnail keys учитывают отдельную filter revision даже для
value-equal filter, не содержат текст/группы. Один consumer/one pending wake;
same-frame scroll coalesces rows без повторного frame запроса, scope/user-action
change отменяет работу. Dispose отписывается и дожидается consumer. Focused
format/verify и Release build 0 warnings/errors; 4 existing ArchitectureTests
PASS (23 ms). WPF hookup, новые deterministic queue/race/retry/call-count tests,
native performance и finite GUI остаются приёмкой после полной logic/visual.
