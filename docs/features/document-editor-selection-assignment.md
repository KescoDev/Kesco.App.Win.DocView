# B12 — переносимое выделение страницы перед WPF layout

Дополнение [редактора](document-editing-assignment.md), logic phase.
Исходные пути CP1251: `PageModel.GetInnerSelectionRectangle` 606–669,
`DocumentImageEditorControl.StartMoveOrThenFragmentSelect` 3639 и
`FinishMovingOrFragmentSelecting` 4046. Это fragment selection, не drag DB stamp.
Не переносить timerFragmentSelection, обновление bitmap, статический mouse state
или расчёт source units одним height коэффициентом. Решения DIV-105/106 записаны
в [едином реестре](../legacy-divergences.md).

1. `EditorPageSelectionViewModel` получает borrowed DocumentEditorViewModel на
   serialized presentation context. Begin требует editable included page и
   current authorized rendered frame. Captures stable page/revision/page geometry,
   transform/crop и одну frame identity; не копирует/создаёт/владеет pixels.
2. Adapter WPF/Avalonia переводит pointer из своих DIP/scroll/zoom/letterbox в
   normalized displayed native page coordinates и передаёт EditingPoint. Begin
   вне page/неfinite отклоняется. Update конечного drag endpoint явно ограничивает
   только transient selection viewport-native bounds; reverse drag поддержан.
3. Inverse captured transform/crop переводит rectangle в source native units,
   не current page после async revision change. Pixel selection snap — DIV-106;
   PDF fractional bounds не меняются. Отображаемый overlay строится обратно из
   actual source selection, поэтому показывает именно будущую crop область.
4. End не меняет Domain/history/dirty, только завершает selection. Zero-area
   selection не даёт crop intent. Captured EditorCropIntent доступен только после
   End и current frame/page/graph; command/queue заново проверяют DIV-105.
5. PropertyChanged source invalidates gesture/selection при frame replacement,
   active page/graph/authority change, unavailable/closed state. Busy отменяет
   активный drag; завершённая selection остаётся, если frame/revision текущие,
   но CanCrop false до конца команды. Unexpected lost mouse capture во время
   drag/Esc вызывает Clear; normal release после End не очищает готовое выделение.
   Model не содержит timers, tasks, DB/IO/codec/native
   handles или WPF. O(1) math на движение, один capture, без per-move logs.
6. View владеет model/listener и disposed до editor view teardown; model никогда
   не dispose borrowed editor. WPF позже владеет actual mouse capture, overlay
   visual/coordinate translation; Core владеет interaction state. Это не сама
   visual phase и не complete editor parity.

После complete B12 logic/visual: native fractions/snapping/all D4/crop origin,
frame/revision/authority invalidation, dialog-delay command guard, no mutation on
begin/update/end/clear, listener disposal; finite GUI reverse/outside drag/crop,
undo/redo и Esc/lost capture. Новые tests/GUI пока не писать по правилу этапа.

Реализация Core Begin/Update/End/Clear и revision-bound crop parameter подключена;
focused format/verify, Release 0 warnings/errors, четыре существующих
ArchitectureTests PASS. WPF coordinate adapter и новый native/service/GUI corpus
ещё не реализованы/не выполнены; это не complete visual/editor parity.

## Подключённый WPF и приёмка (04.10.2026)

`EditorPageCanvas` подключает capture/move/up/lost capture к переносимой модели,
а общий `DocumentEditorSurface` обслуживает main inline и отдельное окно.
Историческая пометка об отсутствии WPF adapter выше больше не актуальна.
При GUI-проверке обнаружено, что глобальный MainWindow PreviewKeyDown перехватывал
Escape раньше редактора: завершённая рамка оставалась активной. Главное окно
теперь оставляет Escape редактору, когда фокус внутри него; сама поверхность
очищает жест и с фокусом на странице, и с фокусом на собственной панели инструментов.
Отмена не изменяет Domain, историю или текущий кадр. Отдельные дочерние диалоги
сохраняют собственные Escape handlers.

`Test-DocViewEditor.ps1` дополнен обратным выделением, Escape, обрезкой и undo/redo
в обоих форматах. Portable regression corpus проверяет дробные PDF bounds,
отсутствие изменений от transient/zero-area/cancel, ограничение внешнего endpoint
страницей и запрет использования старого intent после навигации. Актуальные
результаты запуска: [acceptance ledger](document-editor-acceptance.md).