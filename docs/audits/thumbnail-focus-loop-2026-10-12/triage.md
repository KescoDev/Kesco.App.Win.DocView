# B52-RETRY — цикл загрузки миниатюр после ошибки TIFF

Источник: пользовательский docview_001(1).jsonl, 12.10.2026.
SHA256: c453d2ee18431017bde10762b545b93c362abc4869c3c775c82addbb4fe2e527.
2870872 bytes, 2600 валидных JSONL записей. Сырой журнал в Git не помещать.
Владелец: Б, codex/agent-b-found-tiff-2026-10-12; дополнение к B52, приоритет P1.
Статус: LOG_CONFIRMED / SOURCE_HYPOTHESIS / FIX_PENDING. Координатор GUI не запускал.

## Наблюдения
- Фрагмент UTC 15:04:07.630–15:04:14.142 (18:04 МСК); AppInstance 0de4a496-4cf8-4374-8c8b-3799ef3623db, основной PID5296.
- ImageId11581, pageIndex0: 49 отказов Native decoder за 5.027s, IntegrityViolation / SourceMetadata / PageCountMismatch, Expected5 / Actual4. Bytes791126, metadata Pages5. 147 Error — размножение этих отказов по слоям, не 147 разных причин.
- Для этого изображения 99 viewport requests: 50 с VisibleCount5 и 49 с VisibleCount4. Всего в фрагменте 105 queued viewport requests и 235 SQL starts (158 Content.ImagePage, 53 Content.Copies; остальные относятся также к другим операциям). SQL terminals: 186 Success, 49 Cancelled; SQL timeout/failure не зафиксирован.
- Первый видимый цикл (номера строк файла): 21 ошибка .711114; 26 completion .711839; 27 queue generation519 visible4 .713940; 34 queue generation520 visible5 .716197; 67 следующий отказ .822007. Далее та же последовательность.
- После переключения на ImageId11666: page1131x1600 и thumbnail226x320 успешно декодированы; generation625 завершилась с одним кадром.
- Fatal в этом фрагменте нет. Это не доказательство прежнего dispatcher-paused crash и не доказательство полного зависания процесса. Начало файла внутри уже работающей операции; полное число повторов за сессию неизвестно.
- Focus/input events отсутствуют: связь именно с получением фокуса пока со слов пользователя. Точная source identity запущенного пакета не установлена.

## Вероятная обратная связь в исходниках
Проверены ThumbnailLane.cs и ViewportThumbnailViewModel.cs на a1a8098732b5dc977046e078f3a52a9af85005be.
ThumbnailLane размещает status в Auto-height row; Error меняет status.Text. ScrollChanged учитывает ViewportHeightChange/ExtentHeightChange. SetViewportAsync очищает error и row errors при каждом новом demand. Pump при failure выставляет общую ошибку.
Это объясняет наблюдаемую последовательность: ошибка → статус занимает высоту → viewport5→4 → новая загрузка очищает статус → viewport4→5 → повторный отказ. Это сильная гипотеза по коду и последовательности событий; подтвердить на actual control.
Новый incremental pump сам по себе не устраняет эту связь.

## Исправление и приёмка
1. Воспроизвести synthetic expected5/decoded4 в actual viewer через production session/adapters, включая показ ошибки, focus/click/keyboard/scroll/resize. Оригинальный TIFF не является обязательным входом.
2. Детерминированный terminal отказ не перезапускать от focus/layout/пересечения viewport. Хранить failure для соответствующих context/source identity/revision/purpose и нужной области (page или image); явное обновление/действительная смена источника разрешают новую ограниченную попытку. Не блокировать навсегда transient ошибки. Смена авторизации/документа и поздние результаты остаются защищены.
3. Error не очищать только из-за геометрии. Показ статуса не должен создавать самоподдерживающийся resize/load цикл; сообщение должно оставаться доступным. UI и переход к следующему изображению работают. Не удерживать курсор ожидания после фактического завершения операций.
4. Сохранять пригодные кадры незатронутых страниц при локальной ошибке; authority/integrity invalidation не ослаблять. Для image-wide integrity failure не показывать недостоверные кадры.
5. Проверить отдельно причину Expected5/Actual4: метаданные, выбор копии, фактический обход TIFF directories Native/Managed и сравнение legacy на доступном стенде. Расхождение не доказывает, что ошибочна БД: возможны декодер, копия или данные. Не исправлять БД автоматически, не игнорировать integrity check и не подменять5на4 для обхода отказа. Реальный документ без повторной проверки — REAL_NOT_VERIFIED.
6. Regression: после первого terminal отказа повторные focus/layout события и 4↔5 геометрия не создают новых SQL/decode для той же невалидной identity; явный refresh даёт одну новую попытку без каскада; исправленный/новый источник загружается; healthy image работает; cancel/close завершаются.
7. Диагностика: причина viewport update (selection/focus/scroll/layout/refresh), image/page/source identity, видимый набор, размеры viewport/status, correlation/generation, retry decision и failure classification. Не спамить одинаковым stack trace при подавленной попытке; полное первое исключение сохраняется. Счётчики SQL/decode/start/cancel и actual UI evidence включить в B52 report.

## Границы
Работать в уже назначенных Б thumbnail/session/TIFF файлах и focused tests. Файлы А, protected host, frozen cursor API не менять. Факсы paused, merge не выполнять. SQL120 остаётся отдельным требованием и не лечит этот цикл. Без Full/soak и production writes. Публикация задания не запускает внешний процесс агента.
