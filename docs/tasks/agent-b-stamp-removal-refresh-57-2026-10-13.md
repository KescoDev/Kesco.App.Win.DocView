# B57-04 — снятие подписи со штампом не обновляет изображение
Сообщение пользователя13.10.2026 11:31 МСК: «Снятие подписи штампа не перезагружает изображение».
Статус USER_REPORTED / ACTIVE. Основной исполнитель **Б**, ветка codex/agent-b-pdf-navigation-sql-57-2026-10-13, дополнительно к B57-01…03. Причина пока не установлена, не считать закрытым на основании старых tests.
[План57](parallel-scanner-pdf-sql-57-2026-10-13.md). А владеет UI панели/главным окном и применяет причинно необходимый UI handoff в своей ветке.

## Ожидаемое поведение
После подтверждённого успешного снятия подписи, с которой связан видимый штамп, текущая полноразмерная страница автоматически обновляется и показывает изображение без снятого штампа. Не требовать F5, смены страницы или повторного выбора документа. Панель подписей и изображение согласованы.
Речь о наложенном DB-штампе, а не удалении впечатанных в исходные пиксели отметок или TIFF/Wang/PDF annotations. Исходный файл сам по себе не переписывать.
Сохранить текущие document/image/page IDs, масштаб/scroll, выбор и фокус; удаление одной подписи не должно переключать вариант/страницу. Если пользователь уже перешёл к другому документу, late completion не возвращает старый и не публикует его кадр.

## Установить и исправить цепочку
Проследить actual remove command → confirmed receipt → signature VM snapshot → RefreshRequested/notification invalidation → active preview/editor overlay compose → публикация свежего кадра/ROI. Source candidates:
- DocumentSignaturesViewModel.RemoveAsync/Apply/finally RequestRefresh, DocumentSignaturePanelViewModel.MutationCompleted;
- MainWindow/root refresh queue и классификация notification (message-only vs image/signature);
- PreviewViewModel content/detail/session refresh и сохранённый frame;
- DocumentStampPageComposer/DocumentStampOverlayService operation-local snapshots;
- editor external change/dirty contract.
Проверить, не подавляется ли refresh как «тот же ImageId/ModifiedAt» или «message-only»: подпись/штамп может измениться без изменения image metadata. Подтверждённое снятие должно инвалидировать составленный full-frame/ROI и соответствующие signature/overlay snapshots, даже если файл/metadata прежние.
Различать base pixels и composed pixels; прежний кадр со снятым штампом не должен вернуться из cached/frame-retention пути. Не держать operation-local signature review между независимыми операциями.
Использовать существующий единый refresh route, объединять дубли уведомлений одного завершения. Не повторять mutation для обновления интерфейса и не вводить цикл перечитываний.
**Миниатюры base-only не содержат DB штампов: не очищать/перезагружать их при этом событии**, не сбрасывать sparse rotations/copies/source preparation без реального изменения источника. Current thumbnail/frame identity retain и отсутствие лишнего SQL/decode подтвердить счётчиками.
Current page может требовать повторного чтения свежих signatures/stamps/source checks согласно full-view contract; это не основание возвращать per-thumbnail checks. Shared full-page cache остаётся OFF по умолчанию.
Refresh error после successful remove показывать как «подпись снята, обновление изображения не удалось», не как неуспех удаления/предложение удалить ещё раз. При cancel/refused/uncertain receipt не утверждать, что подпись снята; reconciliation/partial semantics прежние.
Panel-scoped wait из А57-08: обновляется viewer/signature panel, список документов остаётся доступным, старый late completion не сбрасывает новый wait scope. Контракт через handoff с А, shared cursor файлы Б не меняет.

## Проверки/приёмка
- Синтетическая/доступная разрешённая fixture с отчётливо видимым штампом: команда Remove → подтверждённый результат → stamp исчезает из actual displayed full-frame/ROI без дополнительного ввода; подпись отсутствует в панели.
- Исходный file hash неизменен; остальные подписи/штампы сохранены; текущая page/zoom/scroll/selection не меняются; thumbnail decode/SQL=0 из-за одного stamp-only изменения.
- Нет image ModifiedAt change, несколько stamps, visible ROI, смена документа/страницы во время remove/refresh, поздний ответ, cancelled removal, mutation failure/uncertain, post-commit refresh error.
- Main viewer и отдельное окно/доступный editor route проверить в фактически поддерживаемых сценариях; dirty draft не отбрасывать и не обходить права на редактирование.
- Проверять факт обновления картинки, а не только событие RefreshRequested или новую строку в списке. Meaningful regression на stale displayed frame и negative mutation outcome.
- Не снимать реальные пользовательские подписи ради теста; controlled fixture/собственные rollback test данные по текущим правилам. Если actual domain недоступен, status отдельно от source/fixture PASS.

## Владение и отчёт
Б owns Core/Signatures/DocumentSignaturesViewModel.cs, DocumentSignaturePanelViewModel.cs и причинно необходимые non-UI signature producer/service/preview/cache/SQL paths. Это точечное дополнение ownership57. А owns WPF Signatures/DocumentSignaturesPane.cs, MainWindow, surfaces и cursor.
Если defect требует A UI edits, Б публикует exact minimal patch в docs/handoffs/agent-b-57/stamp-removal-refresh.md; А включает его в своё задание. А не меняет одновременно B Core signature файлы.
Добавить B57-04 в общий report Б57 с repro, source cause, fix, exact runtime/tests, counts и остатками. А отражает UI handoff в своём report. Не откладывать до нового общего SQL аудита; исправить в текущем пакете57.
