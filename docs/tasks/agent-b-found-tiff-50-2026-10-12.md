> **Уточнение пользователя 12.10.2026 15:32 МСК:** дополнительно выполнить [B51 — миниатюры без штампов и аннотаций](agent-b-thumbnails-base-only-51-2026-10-12.md). Требование всех слоёв ниже относится к основному просмотру, а не миниатюрам. B51 также исправляет resize без повторной очистки готовых кадров; точное владение указано там.

# B-FOUND-TIFF-50 — найденные документы, курсор, TIFF со штампами и аннотациями

Назначение пользователя12.10.2026 14:39 МСК. Рабочая ветка **codex/agent-b-found-tiff-2026-10-12**, baseline **8b1832f3f1c735c121bb5319a9e088c21e20da5f**.
Б **возобновлён**, прежний WAIT отменён только для этого задания. А независимо продолжает формы/UI в своей ветке.
Сначала [план и исключительное владение файлами](parallel-forms-found-tiff-2026-10-12.md), [разбор журналов](../audits/electronic-forms-tiff-2026-10-12/triage.md) и **L49-07** из [дополнения](agent-a-legacy-interaction-followup-2026-10-12.md). Остальные L49 не назначены Б.

Порядок: воспроизведение/локализация stuck cursor и причинное исправление → известный stamp composition blocker → недостающая TIFF диагностика/Wang совместимость → визуал Found. Все четыре блока обязательны; source work не блокируется отсутствием оригинальных файлов.

## B50-FOUND — вид списка найденных как основного

Жалоба: список найденных визуально отличается от основного списка. Сначала установить точную поверхность/маршрут: переход к «Найденным» в дереве/меню, результат закрывшегося поиска, saved-query results, отдельное окно если оно реально задействовано.
На baseline основной Found route уже использует **один DataGrid Archive.Documents** (MainWindow.CreateDocumentGrid); ArchiveWorkspaceViewModel выбирает DocumentListStyle.Found/SavedQuery, LegacyDocumentListProfile сопоставляет FoundStyle. Это source факт, **не доказательство визуального равенства**.

1. Сравнить Work и Found на одном наборе UI settings/DPI/ширине/языке: шрифт, размеры/высота строк, заголовки, отступы, selection/focus/hover, read/unread glyph и жирность, grid lines, порядок/видимость/ширина колонок, date/number formatting, scrolling и виртуализация.
2. Найти причину различий: другой grid/template/profile, stale style, импорт legacy settings, local styles, контекстные поля. Устранить через единое оформление/общие helpers, не копировать большой второй grid.
3. Сохранить осмысленные различия данных/прав: Work placement/time не придумывать для Found, отдельные пользовательские профили не уничтожать и не копировать настройки Work поверх Found без основания. Общий визуал не даёт Found mutation capabilities Work.
4. Сверить legacy обычный/Found DocGrid и применить те же правила по состояниям. UIA row identity Found.Document.Id сохраняется, не подменяется Work ID. Сортировка/пагинация/выбор/двойной клик/клавиатура/контекстное меню остаются корректны.
5. MainWindow.cs принадлежит А. При нужном wiring использовать exact request, helper реализовать в собственном файле; правила плана обязательны.

Приёмка: viewed before/after для Work↔Found↔SavedQuery, populated/empty, unread/read, длинные тексты, узкое окно, доступные100/150% DPI. Проверить default settings и существующие пользовательские настройки без их destructive reset. Source-only comparison не закрывает visual PASS. Не возвращать Shared.Roots/факсы.

## B50-WAIT — курсор остаётся ожидающим после Found

Отделить фактически ещё выполняющуюся DB operation от залипшего cursor. Не лечить безусловным Mouse.OverrideCursor=null по завершении одной формы.

1. Проследить ShowFoundAsync/SelectAsync/SearchResultsViewModel, load/cancel/reader/connection disposal, DatabaseActivity.ActiveCount, DatabaseWaitCursor.Apply/Restore и всех других writers Mouse.OverrideCursor/Cursor в этом маршруте. Проверить previous=Wait, восстановление чужого устаревшего Wait, утечки leases, пропущенные finally/dispatcher callback, owner close, фоновое обновление.
2. Добавить минимальные диагностические begin/end/scope identity/count и cursor owner/previous/actual/reason там, где без этого нельзя установить причину. Не выпускать диагностику с реальной потерянной операцией в PASS из-за видимого снятия курсора.
3. Единый общий механизм владения DB/global wait — у Б. Сохранить acknowledgement до начала DB access, nested/parallel счётчик, reader/transaction/dispose, запрет UI blocking/DoEvents. Compound transition удерживает ожидание до окончания реальной загрузки; завершение одной операции не освобождает другое активное ожидание.
4. После окончания всех относящихся к операции scopes восстановить фактический исходный/default cursor. Late callback предыдущего перехода не сбрасывает новое ожидание. Не обнулять счётчик вручную, не глотать исключение без освобождения owner, не использовать повторяющийся таймер-reset.
5. Учесть А-owned page loading scope: не ломать ожидание электронной формы. **SignalR background connection к курсору не относится.** Общий контракт/изменение API заранее описать в handoff для А; browser code не править.

Приёмка actual GUI: Work→Found, menu/tree/search completion, Found→Work, empty results, slow SQL/read, exception, cancel, быстрые последовательные переходы, закрытие окна. Две параллельные операции и nested scope с обоими порядками завершения, другой активный wait. После реального completion cursor default; пока scope активен — wait. Проверка не присваивает Cursor/null и не очищает счётчик в harness, иначе недействительна.
Source/unit PASS отдельно от actual GUI. Существующая проблема уходящего foreground принадлежит А; не исправлять её параллельно под видом waiting cursor.

## B50-TIFF — реальные штампы/аннотации и ограничение исходных файлов

**Пользователь не может предоставить исходные TIFF. Не запрашивать их как обязательное условие и не ждать их передачи.** Реальные байты и содержимое аннотаций не вытаскивать в Git/диагностические дампы.
Текущих логов достаточно для классификации отказов и известного SourceEvidence defect, **недостаточно** для доказанного универсального Wang fix:
- DTO TiffDiagnostics превращён в '[DocView.Imaging.Contracts.TiffRequestDiagnostics]';
- UnsupportedEncoding/CodePage0 не объясняет найденную структуру/семантику поля;
- InvalidLength с Expected=Actual196612 не показывает нарушенный диапазон/инвариант.

Б получает от А полностью L49-07: read/decode/render/Wang/stamp transport/contracts/adapters + narrow fixtures/logging. Отдельный полный fidelity benchmark не возобновлять. Пользовательская цель — правильное отображение изображения **вместе со штампами и аннотациями**, не вывод картинки без них.

### Причинные исправления

- **11389/10103:** runtime StampResult/BaseFileEvidenceRetainedAfterComposition. В EditingWorkerTransport.StampComposition.cs составленному кадру присваивается SourceEvidence base-файла вопреки комментарию. Исправить семантику результата; actual compositor regression с НЕПУСТЫМ input evidence, проверяемыми overlay pixels/geometry/page identity. Нельзя исправлять удалением integrity assertion/пропуском штампов. Это первый конкретный продуктовый TIFF/stamp fix, originals не нужны для его source regression.
- **11300/11522:** WangValues UnsupportedEncoding CodePage0. Сопоставить legacy source/parser и точную семантику нуля/ANSI/Unicode/полей. Установить поля/состояние чтения новой диагностикой; generic switch на текущую culture или strip annotations запрещены.
- **11424:** WangEnvelope InvalidLength,196612/196612. Разделить declared/available/offset/end/count/header/body/remaining, overflow/truncation/alignment и точный инвариант. Исправлять parser только по доказанному формату; malformed negative controls сохраняются.
- **11260/7907/7999:** ByteLengthMismatch44442→45550,38650→37244,298220→300834. Разобрать выбор archive copy/metadata/identity. Не править реальные БД/файлы и не отключать сравнение. Предложить конкретное read-only совместимое решение при доказанном legacy data-contract конфликте; неоднозначное решение оставить явным.
- **11381/4744:** SourceOpen AccessDenied. Уточнить file-vs-directory/выбор пути/реальные права обычного пользователя/HResult. Не смешивать с неподдерживаемым кодеком, не менять ACL/запускать под admin.
Полная таблица фактов/строк в triage. Реальный отказ не считается исправленным только потому, что синтетический тест проходит.

### B50-TIFF-DIAG — диагностика, пригодная без оригинала

Расширить текущий общий JSONL/console, не создавать разрозненный новый логгер. Ошибочный запрос должен дать достаточный структурный «паспорт» для синтетической репродукции:
- App/Worker source/build/package/backend/version и binary identity; OperationId/CommandId/DocumentId/ImageId/page/source generation/selected copy, этапы чтения→decode→Wang→stamp composition→publication и причины fallback/отказа.
- Фактически прочитанные TIFF byte order/magic/classic-vs-BigTIFF, file length, IFD/page indexes/offsets/counts, relevant tag IDs/types/counts/value offsets, dimensions/orientation/compression/photometric/bits/samples/planar/strip-or-tile числовые характеристики; не утверждать доступность того, что не прочитано.
- Wang tag/envelope variant/version/codepage source, declared/available sizes, parser position, mark ordinal/kind, entry length/header size, expected range и конкретное правило отказа. Для text encoding — кодировка/длина/числовой статус, **не содержимое текста**; для embedded bitmap — структура/размеры, не bitmap dump. Логировать релевантные failure-neighbour structural записи с конечным бюджетом, а не бесконечный список всех pixel offsets.
- Штампы: число/тип/идентичность/геометрия слоёв и этап, base/overlay/result dimensions, наличие/тип SourceEvidence и смысл StampView; значения typed stage/reason от compositor/worker до UI не теряются.
- Access/metadata: операция открытия и её тип, numeric OS code, ожидаемый/actual size, source selection evidence. Разделить missing/access/integrity/decode/unsupported, не подменять всё generic «TIFF не поддерживается».
- Каждый DTO явно разложить в разрешённые bounded primitives; не включать reflection/ToString произвольных объектов глобально. Если ограничение захвата достигнуто — записать captured/omitted/truncated, чтобы отсутствие поля не означало отсутствия данных.
- Raw console/local-file policy сохранить; этот структурный отчёт не требует содержимого документа/картинок/cookies. Полные исходные TIFF/metadata blobs/base64/hex dump не писать: пользователь не может передавать документы, недопустимо маскировать их копию под лог. Реальные журналы не коммитить.

Диагностика включается автоматически на targeted failure либо через явно описанную настройку уже существующей системы; пользователю не нужен SDK/debugger/ручной разбор файла. Повторное чтение исходника для диагностики учитывать в ownership/identity/cancellation; не трогать байты/атрибуты исходника. Никакой automatic repair/conversion пользовательского TIFF.
Подготовить короткую инструкцию пользователю: сборка/настройка → открыть проблемные документы обычным способом → забрать обычные JSONL, **без передачи TIFF**. Передавать эту инструкцию в handoff координатору, не запускать публикацию/развёртывание самостоятельно.

### Проверки без исходных файлов

1. Синтетические легальные TIFF/Wang cases по legacy/source/spec и числовым структурам логов. Восстановленные cases явно SYNTHETIC_RECONSTRUCTION, не «копия пользовательского файла».
2. Одинаковая read/render семантика Managed/Native; реальные worker IPC, deterministic raster/annotation/stamp expected pixels и negative controls. Нельзя менять backend default для скрытия ошибки.
3. Граничные lengths/codepages/offsets/counts и malformed cases не вызывают crash/hang/излишнюю allocation; не ослаблять guards ради PASS.
4. Actual display fixture TIFF+annotations+DB-stamp equivalent layer показывает все слои, страницы/zoom/поворот/resize и release; не затрагивать signature writes А.
5. Тест конечного JSONL подтверждает все structural поля и причины, никакого '[TypeName]' вместо payload. Synthetic sensitive text/image marker не попадает в структурный passport.
6. Каждый реальный ImageId: SOURCE_FIXED/STRUCTURAL_FIXTURE_PASS/DIAGNOSTICS_READY/REAL_NOT_VERIFIED/DATA_OR_ACCESS_ISSUE отдельно. Невозможность получить оригинал не оправдывает отсутствие диагностики и не разрешает REAL_PASS. После нового пользовательского лога — отдельный review остатка.

## Handoff

Собственные отчёты **docs/audits/agent-b-found-tiff-50-2026-10-12/report.md и report.json**. Статусы B50-FOUND/B50-WAIT/B50-TIFF/B50-TIFF-DIAG, exact source/tree/worker hashes, причина каждой правки, tests/GUI evidence, legacy visual comparison, матрица десяти ImageId, log coverage, инструкция сбора без TIFF, остатки и integration requests.
Requests общих A-owned файлов: docs/handoffs/agent-b-found-tiff-50/integration-request.md. Код подписи/браузера/фокуса А не менять. Product исправления включить обычными commits в свою ветку, не оставлять весь результат только текстовыми предложениями.
No merge/force/reset/clean/rebase; protected host/local/untracked/legacy сохранить. Факсы/close122/full campaign paused. DB cursor на каждом SQL обращении, schema/SQL/cache/default policies общего плана неизменны. После push остановиться до review.
