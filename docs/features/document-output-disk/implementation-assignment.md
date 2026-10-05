# B14.02: контракт до реализации

Исходная точка `19695a12b5ad0ae1dabcfc0107837d5cd4f68381`, локальная ветка
`audit/agent-b-b14-output`. Задание поступило отдельным коммитом после B14.01.
Разрешены только Domain/DocumentOutput, Application/DocumentOutput и этот каталог.

## Ответственность

Domain: DiskOutputRequest принимает существующий валидный Download OutputPlan,
operation GUID, opaque destination GUID и единственный доказанный Download intent
CopyName. Нет путей, нового page graph/rights model/codec, SQL или файлов.
DiskOutputReleaseReview проверяет свежие OutputItemFacts одного элемента против
ReviewedFacts, Download rights/support. Receipt содержит идентичность публикации,
operation/item/destination, реальное логическое имя и длину завершённого artifact;
никаких утверждений о выполнении DB-аудита.

Application: один DiskOutputWorkflow на владельца output UI, один in-flight batch,
без очереди/Task.Run. Последовательно acquire завершённый artifact, prepare
destination/collision, publish через lease, release destination и artifact в finally.
Неудача одного элемента не откатывает успешные и не мешает следующим. Каждый
элемент получает published/skipped/cancelled/failed, либо Unknown только при
неподтверждённом commit. Unknown останавливает дальнейший выпуск; повтор не
автоматический. Busy — skipped для всех, не исчезновение batch.

Порты: IDiskOutputArtifactSource выдаёт завершённую аренду (не renderer),
IDiskOutputPublisher подготавливает destination без final writes и выдаёт lease
публикации, IDiskOutputReleaseFacts читает текущие факты существующего владельца.
Publisher вызывает предоставленный IDiskOutputReleaseGuard после последнего
destination/collision I/O непосредственно перед commit, и не пишет при отказе.
Это последнее наблюдение, не distributed lock и не бессрочное право.

Архивная аренда должна уже содержать положительную identity LogDownload и
совпадающие реальные doc/image ID от внешнего владельца подготовки. Она привязана
к точному request/item: admission нельзя перенести на другой reason/destination.
Acquire не является DB audit API; приложение здесь не пишет/не компенсирует аудит.
Для локальной аренды archive admission запрещён. Нет готового archive artifact
с правильной меткой/admission — отказ до publisher. SQL wiring остаётся Agent A.

## Ownership, ошибки и ограничения

Аренды передаются владельцу только успешным acquire/prepare. При исключении до
передачи ресурсов порт обязан сам освободить их. ReleaseAsync идемпотентен,
имеет независимый cleanup token, удаляет только свои временные ресурсы и никогда
опубликованный target. Borrowed B12/B13 artifact освобождает удержание владельца,
а не source; private coordinators не импортируются.

Workflow имеет конечный общий deadline (default 2 min, configurable <= 24 h),
cleanup каждого lease — отдельный default 15 s (<= 1 min). Порты обязаны соблюдать
token и собственный конечный native/I/O timeout. Workflow дожидается их остановки
и не бросает непослушную задачу в фон. Такой интерфейс не способен насильно
остановить зависший адаптер; supervisor/worker kill принадлежит платформе.
Один artifact и один destination lease одновременно, память — metadata без bytes.

Publisher возвращает completed typed result, в том числе cancelled только если
final effect не было. После подтверждённого commit игнорировать позднюю отмену и
вернуть Published. Исключение/потеря подтверждения после PublishAsync означает
Unknown, не ложный Cancelled/Failed. Некорректный receipt не принимается за успех.
Подтверждённый корректный Published без вызова guard сохраняется как факт с
отдельным ProtocolViolation и останавливает batch: нельзя скрыть уже выпущенный файл.
Cleanup failure отмечается отдельно и не меняет факт публикации.

Replace/skip-on-collision/cancel-on-collision в Download не добавлять: single-editor
UI не переносить в эту цепочку. В acceptance matrix указать их как gated future
integration cases. Skipped означает отсутствие попытки (Busy/остановка после
Unknown/нарушения), а не выдуманный выбор пользователя в collision-dialog.

Перед production wiring Agent A переносит необходимые кандидаты в единственный
legacy-divergences.md и реализует адаптеры/stand проверки. Новые tests/GUI/tools,
реальная запись на диск, audit, Email/Print и shared registry вне этого задания.
После всей логики: focused format/verify, Domain/Application/solution Release build,
существующие Architecture/MVVM regressions, acceptance matrix и локальный handoff.
