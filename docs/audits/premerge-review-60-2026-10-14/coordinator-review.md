# Premerge60 — review 14.10.2026, запрос 16:41 МСК

Проверены А HEAD 80210635d7ff1605b459ccc08fdf93367cbde4f0, Б HEAD 84dcf00c21dc7078e7c29a910349be65777ffb68. Integration до review: 86f4294f8b82c1817221e7d53d657504d1ea2b2e. Решение: **MERGE HOLD**, два конкретных блока ниже. Это code/evidence review; координатор не запускал Windows GUI/build.

## R60-I01 — P1, обязательные integration artifacts отсутствуют в product tree
В обеих агентских ветках отсутствует src/DocView.Presentation.Wpf/MainWindow/MainWindow.MenuConsumers60.cs. Б объявляет optional partial BindMenuConsumerPorts60, но его реализация пока только docs/handoffs/agent-b-60/MenuConsumerHosts60.cs. Поэтому обычное объединение веток оставит ports пустыми: отсутствуют новые file Open/Properties, HTTP/membership/batch callbacks.
Typed form service registration/shutdown, secondary consumers и EndWork расширение также переданы отдельными patch-файлами, а не включены в A product source. Б AddForm availability уже зависит от typedFormAdmission60, который без composition не создаётся.
Новая metadata compatibility в renderer уже product, а изменения navigation/thumbnail page bounds пока только page-count-display-A80210635.patch. Без него физически лишние страницы относительно SQL недоступны либо границы списка расходятся с открытым файлом.
Обе стороны прямо признают pending A application. Простой Git merge не применяет документы .patch. Ответственный А; Б предоставляет окончательный source pin.

## R60-B04 — P1, сбой mail stub препятствует показу исправного изображения
ProcessPageRenderer.RenderArchiveCompatibleAsync получает успешный frame, затем до return выполняет await mismatchNotifications.EnqueueAsync. FilePageCountMismatchOutbox.EnqueueAsync выполняет CreateDirectory/FileStream/Flush/Move; IOException/UnauthorizedAccessException не обрабатываются как отдельная ошибка уведомления и выходят из render.
Таким образом при отказе записи PendingErrorMail валидный восстановленный frame не возвращается. ArchivePageCountMismatch60Tests покрывает успешное durable сохранение/дедупликацию, но не этот отказ.
Требуется отделить уведомление от результата отображения: файловая ошибка явно диагностируется, не считается успешно отправленной/сохранённой, но frame остаётся доступным. Cancellation/shutdown продолжает отменять операцию. Ответственный Б. Это источник-установленный error path, не заявление о воспроизведении на пользовательской машине.

## Что принято / пределы доказательств
- Предыдущие A scanner/rotation/row исправления остаются принятыми. Новые host capabilities проверены по source и A checkpoint: 19 focused tests, 13 WPF checks; это не итоговая маршрутизация всех меню.
- B combined Native build и 21 focused test, по 30 WPF checks/theme относятся к A80210635 + Bbbcfd56 + локальным integration artifacts. Они не совпадают с деревом обычного merge.
- Поздний clipboard pin67ff6649 отдельно дал 47 checks/theme с независимыми Framework readers. Исправление Unicode CF_HTML обосновано. Отказ воспроизводить неработающий legacy serialized DocViewCopy обоснован указанным Framework fixture; универсальную совместимость с неизвестными внешними клиентами не заявляем.
- TIFF Wang Marker и UTF-8/1251 изменения просмотрены. B сообщает реальный corpus36/38 pages и отдельную проверку11562; private originals/evidence в Git не публикуем. Это не все возможные TIFF.
- Незавершённая legacy parity (Loop/outer-scanner/pickers, delete/read facts, existing-child picker) остаётся OPEN, не объявлять готовой. Production SQL/UNC/live server gates также не закрыты synthetic evidence.
- Protected metadata blob во всех трёх ветках abf9a00dd0f61be53ee2f8530d805368d6b83e76; содержимое не читалось.

[Приоритетные исправления](../../tasks/premerge-fixes-60-2026-10-14.md). Ветки прежние; в integration этим review публикуется только документация, не product merge.
