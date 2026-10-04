# B12.02 — переносимые диалоги заметок TIFF/PDF

Дополнение [задания аннотаций](document-annotations-assignment.md) до реализации.
Один MVVM-контракт для четырёх команд: маркер, рамка, текст, заметка с фоном.
Фаза: логика; WPF visual и новые tests/GUI — после всей логики B12.

## Проверенные источники

Legacy `Kesco.Lib.Win.DocumentImageEditor/Dialogs/TiffAnnotation{Marker,Frame,Text}Dialog.cs`
и `DocumentImageEditorControl.Set* TiffAnnotation/Edit* TiffAnnotation`:
маркер — жёлтый с alpha 50; рамка — красный с alpha 128 и relative thickness
0–1000; текст — Arial 12 points и непрозрачный чёрный; заметка — жёлтый фон
alpha 128 и рамка 5‰ меньшей стороны. Толщина рамки/заметки не меньше двух
исходных raster pixels, относительное значение переводится с усечением.
При изменении цвета текста alpha принудительно 255. FontDialog разрешает выбор
семейства/размера/начертания; современный View не должен привлекать WinForms.

Legacy добавляет provisional mark до диалога, меняет его при вводе и откатывает
Cancel. Текст поступает через 500 ms timer; OK может ждать очередного tick.
`UndoTiffAnnotationEdit` не содержит ULineSize. Решение [DIV-085](../legacy-divergences.md#div-085--undo-восстанавливает-полную-геометрию-и-стиль-аннотации)
распространяется на detached confirmation без таймера и точное сохранение
неизменённой толщины при изменении только цвета.

## Контракт реализации

- `EditorAnnotationDialogViewModel` заимствует editor, захватывает hydrated
  included page/revision и полный исходный mark. Новый mark имеет один stable ID;
  bounds приходят из существующего source selection, не из viewport/preview.
- Draft text/style — только локальные bounded значения; нет provisional graph
  mutation, native font/image, SQL, IO, timers или background tasks. Публикации
  editor инвалидируют захват при page/revision/authority/selection change;
  stale dialog не переносится на новый документ автоматически.
- Сохранить legacy defaults и explicit control ranges. Для PDF относительная
  толщина рассчитывается на существующем legacy source grid, затем переводится
  в native points по его DPI. Raster width — целые source pixels. PDF bounds
  остаются native points; текстовый размер всегда physical points.
- При открытии existing mark сохранять полный исходный стиль/текст/width;
  отображаемое округлённое relative value не должно само менять исходную толщину.
  Только явное изменение thickness пересчитывает её. Read-only/opaque marks не
  открываются как редактируемые. Группа/индекс/ordinal/geometry не редактируются
  стилевым диалогом; Application по-прежнему назначает current author.
- Latest text/font/colour values применяются немедленно к локальному draft.
  View ограничивает ввод Domain text budget; model также ограничивает его.
  Невалидный NUL/text/style запрещает confirmation с безопасным статусом,
  без вывода содержимого в log. Cancel/close освобождают подписку; bounded metadata
  освобождается вместе с владельцем окна.
- `TryAccept` возвращает один revision-bound intent, не выполняет owner mutation.
  Parent явно вызывает и наблюдает существующий Add/EditAnnotationCommand;
  его bounded owner queue повторно проверяет permissions/revision/author и
  записывает целое действие в общую историю. Native encoding/font capability
  остаётся проверкой worker, локальный accept не является save receipt.

## Приёмка после всей логики и visual

Defaults/control ranges, two-pixel minimum, fractional PDF source grids, untouched
width/alpha/font preservation, edit only intended fields, author recheck, whole
undo/redo, immediate text→OK, Cancel without dirty, multi-view delayed publication,
selection/filter change, close/revoke/busy, bounded invalid inputs. WPF dialogs
~80% legacy composition; finite supervised GUI create/edit/cancel/undo для TIF/PDF.
Сборка/existing regressions не подтверждают эти новые сценарии.

## Промежуточный статус 04.10.2026

Portable model/defaults/source-grid mapping реализованы; новый и existing dialog
захватывают identity/revision и проверяют immediate current owner publication.
На OK выдаётся один intent без provisional mutation/timer; текст/стиль ограничены,
неизменённые width/alpha/font сохраняются. Scope change инвалидирует диалог,
temporary busy только отключает OK; dispose отписывается. Focused format/verify,
Release build 0 warnings/errors, 4 existing ArchitectureTests PASS (21 ms), plan
consistency 42/21. WPF, новые dialog/domain/race/native/GUI cases ещё не выполнены.
Дополнение current-publication guard: Draft возвращает null, а text/font/colour
getters скрывают данные после scope change/confirmation/cancel; private bounded
draft остаётся только у владельца model. Late notification не разрешает старый
текст к отображению; stale binding cleanup не меняет Font. Новая regression
проверка revocation/late projection следует всей B12 logic/visual.
