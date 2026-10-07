# A-DEV-06 — законченный сценарий поиска и выбора документа

Назначено 07.10.2026. Ветка codex/agent-a-development. Предыдущий A-DEV-05 принят в source/synthetic-evidence scope; это не production acceptance.

## Результат
Пользователь задаёт/меняет запрос, выбирает документ, просматривает связи и изображение, открывает отдельное окно, возвращается к исходному запросу и закрывает окна без reentrant Close, зависания или позднего результата старой загрузки. Это единый этап реализации, не отдельный восьмичасовой этап тестирования.

## Последовательность работы
1. Прочитать AGENTS.md, migration-progress.csv, детальные B00–B20 и feature assignments поиска/каталогов, действующие DIV и review B-UI-04. Сопоставить существующий сценарий с legacy. Составить краткий список реальных пробелов до изменений; уже готовые функции не переписывать.
2. Исправить BUI04-A-CLOSE-01 в принятом окне выбора. Координатор передаёт exact B blob 44797f398f35f81387274460dea12591b4f3d262; перенос сохраняет две visual-only настройки шрифтов меню, других отличий от A нет. Close после синхронно завершившегося Dispose не должен повторно входить в ещё выполняющийся OnClosing. Закрытие/отмена/owner shutdown должны иметь одного владельца, завершать completion после фактического закрытия, наблюдать ошибки и завершать принадлежащие задачи. Не использовать DoEvents/sync waits.
3. Довести связку FoundSearchWindow → SearchQueryReviewWindow/LookupWindow → SearchDocumentPickerWindow: сохранение исходного draft при «Изменить», выбор и повторная проверка доступа, отсутствие устаревшего preview после быстрой смены выбора, cancel during initial load, повторное открытие после cancel/error. Исправлять подтверждённые пробелы в A-owned Views/Core/application, сохраняя существующие контракты B-reserved Views.
4. Довести связанные незавершённые состояния A-owned Lookup/FoundSearch/QueryReview: loading/empty/error/retry, корректный фокус и возврат в вызывающее окно, конечное освобождение owned subscriptions/preview/worker. Проверить текущий backlog BUI-F06 и catalog-worker-startup-read-flakiness в этом сценарии: одна ограниченная воспроизводимая диагностика, исправление установленной причины; при отсутствии воспроизведения сохранить конкретный статус, не крутить случайные прогоны.
5. Если основной сценарий закончен, продолжить соседний связный A-owned сценарий SharedFolderMembershipWindow: завершить обнаруженные пробелы по существующему feature contract и legacy, без новых DB writes. Если он готов — не создавать искусственную работу, зафиксировать готовность для следующего визуального batch.

## Границы
А владеет переданным SearchDocumentPickerWindow, FoundSearchWindow/**, Catalog/LookupWindow.cs, Search/SearchQueryReviewWindow.cs, Folders/SharedFolderMembershipWindow.cs и требуемой существующей логикой/тестами вне 30 B-reserved Views. Не менять эти 30 файлов, B-only CompletedDialogVisuals, tools/validation/ui-parity/**, публичные контракты используемые Б. Новые инструменты только tools/validation/search-workflow/**; общие инструментальные файлы не менять.

## Приёмка и handoff
Регрессия обязана различать синхронный и асинхронный cleanup, повторный close/owner close, ошибку cleanup и поздний selection result. GUI: один связный прогон затронутого поиска/выбора/возврата/закрытия на выделенном стенде; blocked честно обозначать. Не заявлять production parity по simulator.
Опубликовать docs/audits/agent-a-search-workflow-handoff.md: source/tested SHA, сделанные функции, реальные результаты/ограничения, список READY_FOR_VISUAL файлов, remaining findings. Обновить свой migration progress без изменения coordinator ownership/state. Сохранить принятое оформление Б.

## Общие ограничения и проверки
Около 8 часов — ориентир содержательной работы, не обязательная выдержка времени. Выполнить весь связный пакет без остановок после каждого исправления. В процессе только целевые существующие проверки; новые регрессии — для реального риска после реализации блока. Один итоговый полный gate, если требуется правилами проекта; не повторять успешные прогоны после docs-only правок. GUI покрывает только изменённые пользовательские переходы/компоновки, без повторения прежней полной матрицы. При внешней блокировке продолжать независимые части.
Shared GUI/SQL — последовательно через принятый exclusive lease, fresh preflight после каждого acquire, конечные deadlines, actual exit собственных процессов. Не обходить fail-closed inventory, не завершать чужие процессы, не менять ACL, общие supervisor или системный DPI. Нет production, DDL/schema checks, новых server-visible DB write patterns, B14 activation, browser replacement. LegacyParityVisuals/CommandIcons immutable. Не коммитить секреты/персональные данные.
Скриншоты и embedded evidence bundles не входят в integration/main; использовать отдельные evidence paths и pinned ссылки/manifest, продуктовые иконки не удалять. Сохранять прежние evidence. Ordinary push только своей ветки, затем handoff и ожидание review.
