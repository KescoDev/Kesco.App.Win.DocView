# B51 — миниатюры без штампов и аннотаций; обновление только изменившихся страниц

Решение пользователя 12.10.2026 15:29–15:32 МСК: убрать штампы из БД с миниатюр; дополнительно убрать наложенные аннотации. Это явное уточнение B50-TIFF: требование полного отображения слоёв сохраняется для основного просмотра, но **не для миниатюр**.
Исполнитель — Б, существующая ветка **codex/agent-b-found-tiff-2026-10-12**. B50 остаётся действующим. Никакой новой ветки, merge или запуска внешнего агента публикацией этого документа нет.

## Требуемое поведение

- Во всех полосах миниатюр просмотра и редактора показывать базовое изображение страницы без отдельных слоёв: DB stamps, встроенные TIFF/Wang annotations, PDF annotations и несохранённые наложенные аннотации редактора.
- Отметки, уже впечённые в пиксели исходного изображения либо обычное содержимое PDF-страницы, остаются. Не ретушировать документ, не менять файл, не выполнять destructive flatten/removal.
- Основной просмотр, редактирование самих слоёв, печать, экспорт и сохранение продолжают учитывать штампы и аннотации по прежним контрактам. Нельзя считать TIFF full-view исправленным потому, что теперь открылась миниатюра без аннотаций.
- Это установленная политика миниатюр по умолчанию, без нового пользовательского переключателя. Не добавлять запросы за индикатором штампа/аннотации.
- Физические изменения базовой страницы (поворот, замена, обрезка и т.п.) отражаются в миниатюре. Изменения только наложенных слоёв не запускают её растровую перегенерацию.

## Реализация

1. Проследить просмотр и редактор end-to-end. DocumentRenderPurpose.Thumbnail сейчас сам по себе не гарантирует отсутствие слоёв внутри decoder. Передать явную семантику base-only до реального worker/backend; не выводить её из размера картинки или общего глобального флага.
2. Для миниатюр исключить ComposePageAsync/DB overlay path. Не обращаться к Signature.Read, Stamp.Page, Stamp.OverlayAppearance и stamp compositor ради миниатюр. Общие проверки доступа, версии источника и поворота сохранить.
3. TIFF/Wang и PDF annotation loading/rasterization пропускать на ранней границе именно в режиме thumbnail. Не декодировать/накладывать слои, чтобы затем скрыть результат. Корректность базового файла/IFD/размеров/границ/страницы по-прежнему проверяется. Ошибочная отдельная Wang-аннотация не должна ломать пригодную базовую миниатюру; это не разрешение игнорировать повреждение базового изображения или скрывать проблему full-view.
4. Не допустить смешения кэшей: базовая миниатюра и полнослойный preview — разные результаты. Ключ/тип результата/worker protocol должны выражать render purpose и фактическую политику слоёв; проверить existing defaults и совместимость caller/worker. Не допускать попадания кадра со слоями из другого пути в base-only cache.
5. При resize/scroll делать разницу наборов страниц. Существующие PageThumbnail/Frame и WPF BitmapSource для оставшихся видимыми страниц сохранять. Загружать только добавившиеся/реально устаревшие страницы, отменять только ненужные операции. Не обнулять весь visible набор перед каждой загрузкой.
6. Геометрия панели меняет только расположение готовых плиток. Сохранить virtualization/recycling, bounded memory/prefetch, cancellation и late-generation guard. События обновления содержимого/отзыва доступа должны по-прежнему инвалидировать нужные кадры; resize не является таким событием.
7. Не перепроектировать все SQL-проверки или переводить всю загрузку в неограниченный параллелизм. Убрать именно ненужный overlay path; оставшиеся запросы используют общий DB wait cursor. Default full-page cache OFF и Managed backend сохраняются.

## Владение файлами — уточнение B50

Б получает узкое исключительное владение следующими файлами для B51:
- src/DocView.Presentation.Core/Content/ViewportThumbnailViewModel.cs;
- src/DocView.Presentation.Core/PreviewViewModel/PreviewViewModel.Session.cs;
- src/DocView.Application/Content/DocumentContentCatalog.cs;
- src/DocView.Application/Content/DocumentRenditionCache.cs;
- src/DocView.Presentation.Wpf/Content/ThumbnailLane.cs;
- src/DocView.Presentation.Wpf/Content/ThumbnailTilePanel.cs;
- src/DocView.Presentation.Wpf/Content/ThumbnailVisuals.cs;
- src/DocView.Presentation.Core/DocumentEditorViewModel/DocumentEditorViewModel.Thumbnails.cs;
- src/DocView.Presentation.Core/DocumentEditorViewModel/EditingPageThumbnail.cs;
- src/DocView.Presentation.Wpf/DocumentEditor/EditorThumbnailLane.cs.
Нужные imaging contracts/decoder/worker/render transport остаются в уже назначенном scope Б, включая PDF read-render только для thumbnail layer policy. Новые узкие helpers/tests допустимы в соответствующих каталогах.
А эти файлы не меняет. Если работа уже начата — сохранить её и передать exact commit/diff через handoff, не reset/clean. Прочие PreviewViewModel/DocumentContentSurface/DocumentEditorSurface/MainWindow/Program/desktop lifecycle принадлежат прежним владельцам; wiring через exact integration request. Protected DocumentEditingHostService.cs не читать/не менять.

## Доказательства и приёмка

- Synthetic TIFF с видимой Wang-аннотацией, PDF с видимой аннотацией, DB stamp и draft annotation: миниатюра без каждого отдельного слоя, full-view с ним. Впечатанный в базовые пиксели контрольный штамп остаётся в обоих режимах.
- Проверить реальные worker IPC и выбранные сборочные Managed/Native пути; не ограничиваться mock renderer. Невыполненные варианты честно NOT_RUN.
- Счётчики thumbnail-only операции показывают ноль signature/stamp SQL и compositor/annotation rasterizer вызовов. Соседний full-view может законно читать штампы: различать операции по purpose/correlation.
- Resize при неизменном видимом наборе: ноль дополнительных SQL, decode, composition и замен готовых bitmap. При добавлении страниц — работа только для добавленных; сохранённые плитки не мигают. Повторная прокрутка, отмена, смена документа/версии/поворота, disposal и отзыв доступа не публикуют чужие/устаревшие кадры.
- Основной просмотр/печать/export/save не теряют слои; изменение thumbnail policy не ослабляет integrity checks full-view. Без оригинальных файлов реальные TIFF cases остаются REAL_NOT_VERIFIED.
- Целевые конечные GUI проверки разрешены по B50, без Full/soak/общего stand lock. Отдельно source/unit/worker/GUI evidence.
- В отчёте B50 добавить статус B51, изменённые paths/контракты, счётчики до/после, remaining failures и exact source/worker identity. Поведенческое отличие записать как решение пользователя в DIV до реализации; если общий DIV уже редактирует А, согласовать exact entry через handoff и одного владельца файла.

## Связанное наблюдение, не доказанная причина

В docview_004.jsonl 12.10.2026 15:07:33–15:07:41 МСК зарегистрированы десять InvalidOperationException WPF «Работа диспетчера приостановлена, но сообщения по-прежнему обрабатываются». Последняя SQL-команда перед первой ошибкой завершилась за 11 мс. Это не доказательство сбоя TIFF decoder и не старый close122. Не объявлять этот сбой исправленным по результату ускорения миниатюр. При воспроизведении сохранить полный стек/состояние и передать А через handoff; desktop exception observer/lifecycle не править параллельно.

Факсы paused; B50 и остальные ограничения плана сохраняются. Реальные JSONL/TIFF/дампы в Git не переносить.
