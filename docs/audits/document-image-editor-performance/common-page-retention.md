# Единая политика хранения full-page frames: ёмкость 1 / n

Уточнение пользователя 08.10.2026: OFF удерживает только текущий загруженный кадр, ON — до n кадров; загрузка, проверка, отмена и публикация должны использовать один путь. Это требование включено в аудит и будущий implementation batch. Текущие production-файлы не изменяются в этом задании. OFF остаётся default.

Это bounded LRU, а не FIFO: повторное использование делает запись самой свежей. Единый объект получает `MaximumEntries = 1` для OFF и `MaximumEntries = n` для ON, а также независимый `MaximumBytes`. Для ON штатные ограничения — 8 записей / 128 MiB; thumbnails имеют свой бюджет. Вытеснение убирает ссылку владельца кэша, но не освобождает кадр, пока UI его показывает. При OFF переход A→B вытесняет A, возврат B→A требует загрузки; никакой истории кадров нет.

Нужно различать изменение политики и текущее поведение: в pinned baseline OFF вообще не читает/заполняет full-page bucket, а displayed frame удерживается VM. Поэтому OFF=capacity1 — предлагаемый общий объект хранения, не описание уже реализованной настройки. Повторный запрос того же текущего кадра может быть удовлетворён этим объектом только после тех же проверок полномочий/source/generation. Смена страницы, размера, фильтра или revision не разрешает неподходящий hit.

## Общий путь

1. Захватить immutable rendition key: source identity/generation, PageId/page generation, view/annotation generation, requested dimensions/orientation, purpose. Не хранить содержимое annotations в ключе. Whole-graph expected revision остаётся проверкой разрешённости операции, но не инвалидирует pixels неизменённых страниц.
2. Одинаково для обеих ёмкостей проверить source seal/authority и cancellation. Под lock получить frame и обновить LRU; IO, decode и await выполняются вне lock.
3. При miss один bounded renderer, latest desired demand и конечный deadline; никаких отдельных OFF/ON worker/scheduler paths. Существующий in-flight request может быть объединён только при точном ключе, с явным ownership и независимой отменой потребителей.
4. После decode повторно проверить source/authority и generation владельца. Cancel/close/revocation исключают insertion и publication. RemoveOwner должен увеличивать generation, чтобы поздний результат не вернул запись после удаления.
5. Добавить immutable reference через общий `Put`, одновременно соблюдая число записей и байты. Слишком большой кадр не входит в историю, но текущий потребитель может показать его в существующем display bound. Учитывать BGRA и WPF bitmap copy раздельно, без двойного счёта общего буфера.
6. Публикация UI проверяет desired key и completed rendition, а не только attempted key. Кэш hit не устраняет выявленную A→B→A ошибку coordinator. Обновление одной страницы уведомляет только её thumbnail row и текущий full-page view.

## Параметрическая проверка

Один набор сценариев запускается с capacities 1, 3, 8, с budget меньше/больше суммы кадров: одинаковый current hit; A→B→A; LRU touch; count/byte eviction; oversize frame; dimension/view/page/source change; независимые owners; cancel до/во время decode; late completion после edit/close; undo/redo; remove owner; renderer failure/restart; frozen display copy; source hashes. Thumbnail cache не зависит от full-page capacity.

`cache-contract` выполняет общий набор capacity/count/byte/key/owner/thumbnail assertions на настоящем `EditingRenditionCache` pinned assembly через reflection; отдельно проверяет штатный disabled bypass. Это проверка bucket. `cache-session` использует настоящий factory/session/provider/native worker: OFF и capacities1/3/8, revisit counts/hashes, unsupported source evidence, dimensions, rotate/undo, stale revision, cancellation до/после native result, synthetic authority revocation и owner close. Synthetic ports не доказывают реальный SQL permission workflow. `ui` и `ui-full-cache` используют один WPF harness и один factory/session/renderer pipeline, отличаются только штатной опцией Enabled. Revisit calls/pixel hashes, edits, active scrolling и normal close записываются одинаково. `ui-lifecycle`/`ui-full-cache-lifecycle` проверяют один путь закрытия/rapid navigation с двумя настройками. Наличие общего механизма уменьшает поверхность расхождений, но не отменяет запуск регрессий при нескольких capacities. После расширения RAM bucket contract и native-session OFF/ON1/3/8 прошли. WPF OFF/ON подтвердили46одинаковых warm frames, native renders46/0; подробности и lifecycle findings — в report/receipt. OFF=capacity1 остаётся предложением общего объекта хранения: существующий disabled bypass автоматически не заменён.

## Production ownership и приоритет

Файлы владельца Б: `src/DocView.Application/Content/DocumentFullPageCache.cs`, `src/DocView.Application/DocumentEditingSession/EditingRenditionCache.cs`, session render/retirement, Core rendering/coordinator и WPF presentation. Сначала исправить completed-versus-attempted publication и per-page invalidation; затем согласовать единый retention object со viewer и draft paths. Не добавлять sync waits, таймер или cache switch в UI. Сохранить defaults, DB read/write patterns, source seal и worker/job bounds.
