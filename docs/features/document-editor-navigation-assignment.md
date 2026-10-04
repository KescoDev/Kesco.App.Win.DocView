# B12 — переносимая навигация редактора

Контракт до реализации, дополнение [редактора](document-editing-assignment.md).
Legacy `ImageModel.GetSortedPages/GetNextPageModel` 1394–1469 и кнопки previous/
next `DocumentImageEditorControl`: current order, пропуск исключённых страниц,
stable source identity независимо от display position. `GetSortedPages` строит
сквозную нумерацию included pages без пропусков deleted positions.

Добавить в существующий DocumentEditorViewModel typed First/Previous/Next/Last
и ввод one-based included-page number. Использовать уже построенные Included и
IncludedIndices; O(log pages) binary search вместо O(pages) IndexOf на каждое
уведомление. Число/ordinal — display metadata, не источник DB/permission identity.
Невалидный/пустой/вне диапазона номер не меняет selection, сообщает safe error;
input bounded 12 chars и не логируется. После порядка/selection change показать
актуальный ordinal, без сброса ввода на каждом loading notification.

Навигация — window-local selection, без Domain mutation/history/dirty.
WPF-lane должна доводить активную страницу в видимую область при её смене,
перестановке страниц и повторном показе ленты, как legacy
`DocumentImageEditorControl.ScrollListViewThumbnailsToPageSafeTread` (EnsureVisible).
Один coalesced Dispatcher callback вызывает ScrollIntoView для текущего stable
page, без UpdateLayout, таймера или загрузки промежуточных страниц. Уведомления
рендера не прокручивают ленту обратно после ручного scroll. Pending callback
отменяется при unload/dispose. Проверка: прямой переход 1→200 с ограниченным
числом realized rows и реальными pixels выбранной миниатюры.
Команды наблюдаются общим AsyncUiCommand/ILogger lifetime и parent notifications;
собственная синхронная selection выполняется до возврата Task.CompletedTask.
Навигация разрешена во время passive inspection/render, чтобы отменить старый
viewport demand; физическая команда/resolution/projecting запрещают её.
Обработчик selection не может поменять target во время принятой physical command.
Все page/frame invalidations, stale owner gate и viewport scheduling сохраняются.

WPF/новые проверки после всей B12 logic: first/last boundaries, exclusions and
delete-all/restore/reorder/insert/undo, typed input invalid/stale/large lists,
no dirty/history change, navigate during lazy load, command busy→ready, finite
GUI keyboard/page switching. Build/existing regressions не являются их приёмкой.

Промежуточно 04.10.2026: навигация и bounded input реализованы, current included
ordinal/shift availability используют immutable binary index. Passive loading не
запрещает переход; accepted physical command запрещает selection retargeting.
Focused format/verify, Release 0 warnings/errors, 4 existing ArchitectureTests
PASS (115 ms). Новые navigation/large-list/cancel/UI проверки ещё не проведены.
