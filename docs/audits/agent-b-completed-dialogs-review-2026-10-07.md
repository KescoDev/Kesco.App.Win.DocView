# B-UI-04 — review completed dialogs, 07.10.2026

Проверены head `07b5f5db5b6c06873154e3b5ab02655c080a9dd9`, product
`651c11c597447a40b71d83008df420515fe89bf0`, evidence
`2192fce73b03a1d5ab7afdb2814574dcc4be38af` и handoff
`b783f2c06e3b0fb98b2644c99a4e19a74ce36d8a`.

Фактический product diff: 9 файлов из exact31, только layout/font/wrapping/size
выражения; 22 View сохранены. Models, handlers, commands, predicates, SQL,
projects, shared resources, LegacyParityVisuals и CommandIcons не менялись.
Изменения улучшают читаемость статусов/длинных имён, минимальный FolderMove и
шрифт существующих menu popup без найденного изменения поведения.

Координатор скачал и открыл все 64 PNG: 31 before, 31 after и 2 сохранённых
первых failure. Все SHA-256 совпали с manifest. Просмотрены все 31 пары:
визуальные изменения в заявленном 96-DPI synthetic scope подтверждены. Две пары
SearchDocumentPicker — capture-only: baseline и итоговая сборка падают при
закрытии после menu route. Legacy executable и higher-DPI не доступны, поэтому
результат остаётся SOURCE_REFERENCE_ONLY, не full legacy parity.

Исполнитель сообщил Release build 0 warnings/errors, 68 portable tests PASS и
21 GUI state; координатор Windows/GUI не запускал. SQL не использовался.

## B04-R1 — OPEN, validation guard

`tools/validation/ui-parity/Test-CompletedDialogs.ps1` проверяет процессы до
ожидания mutex, но после обычного/new acquire не повторяет обязательный preflight;
проверка есть только в abandoned catch. Между ранней проверкой и acquire остаётся
race. Перед release wrapper проверяет один сохранённый probe identity, но не
сохраняет полный достоверный inventory собственных потомков/релевантных survivors.
Поэтому старые receipts не получают ретроактивную квалификацию новым правилом.

Нужен узкий [follow-up B04-R1](../tasks/agent-b-completed-dialogs-review-followup.md):
исправить только B-owned wrapper и focused guard tests, без повторения 31-state
GUI matrix или full2141.

## BUI04-A-CLOSE-01 — OPEN, functional baseline blocker

`SearchDocumentPickerWindow.OnClosing` при уже завершённом drain повторно вызывает
`Close()` внутри текущего close и получает WPF VerifyNotClosing /
InvalidOperationException. Это воспроизводится на baseline62d0aed и final651c11c,
не введено визуальными правками Б. Б правильно не менял lifecycle.

Файл остаётся frozen: Б больше не меняет его product source, А не правит до
отдельного exact source transfer принятого B blob. Такой transfer/production
integration этой автоматизацией не выполняется. Ownership revision6 фиксирует
pending transfer; после безопасной передачи lifecycle исправляет А.

## Итог

Визуальный source/evidence B-UI-04 принят в описанном 96-DPI SOURCE_REFERENCE_ONLY
scope; весь пакет ещё не закрыт из-за B04-R1 и BUI04-A-CLOSE-01. Все 236 evidence
PNG (172 прежних + 64 новых) исключаются из integration/main; B branch остаётся
их pinned источником. Product integration/production acceptance не выполнены.
