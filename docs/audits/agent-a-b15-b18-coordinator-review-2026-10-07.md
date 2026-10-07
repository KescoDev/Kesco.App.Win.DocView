# Review A-B15-B18-01 — 07.10.2026

Решение: **CHANGES_REQUESTED**. Проверен опубликованный `b7fa8e16b5310b1e93c08ffb1fddd6946efac28e`, tree `422156dc1be76c8d106416f74277a4c32b6ede69`, относительно общей базы `e6b72613082f0486f8f9b71ff4784ee6e85ddbce`.

Проверены diff, исходники новых workflows/VM/views/adapters/tests и handoff MD/JSON. Сравнение validated source `01a7f677185d99ec69cbe6645e07d5c7349858d2` с опубликованным HEAD показывает только документацию/координацию: продукт и тесты после проверки не менялись. 54 PASS/0 FAIL/0 SKIP, 7 закрытых окон и Guard release — результаты исполнителя из receipt, а не независимый запуск координатора. В среде координатора нет dotnet/Windows; ниже — конкретные дефекты, установленные по исходникам и последовательности вызовов. Существующие тесты их не покрывают.

## A1518-R1 — P1: повторный импорт после Unknown обходит защиту от дублей

- `src/DocView.Presentation.Core/Acquisition/AcquisitionViewModel.cs:46–49`: каждый вызов ImportAsync создаёт новый Guid; capture исходного intent не хранится, Receipt не проверяется.
- `src/DocView.Presentation.Wpf/Acquisition/IncomingFilesWindow.cs:18`: Import доступен повторно после завершения операции; `OwnedFeatureViewModel` блокирует только одновременно выполняемую операцию.
- Сценарий: consumer начинает сохранение и теряет ответ → DeliveryCoordinator возвращает Unknown → тот же выбор остаётся → повторное нажатие создаёт другой intent → journal не находит его → consumer вызывается второй раз. То же возможно после Accepted, поскольку оригиналы и Selected сохраняются.
- Защита coordinator действует по intent ID, поэтому сама по себе не устраняет этот путь. Это риск повторного создания документа/добавления страниц при подключении B13, даже если исходный файл не удаляется.
- Нужен стабильный capture одного импорта, отдельное разрешение нового действия и отсутствие повторного dispatch при Unknown; сохранение восстановления через существующие B13 contracts согласовать с Б. Refresh/preview/reselection не должны незаметно обходить pending intent.
- Доказательство исправления: VM→workflow→fake consumer, эффект + потеря ответа, последовательный повтор/refresh/reselection без второго эффекта; Accepted-repeat; доказанный NotStarted допускает явное исправление/новую попытку. Отдельно владение streams/retained cleanup.

## A1518-R2 — P2: ошибка ввода навсегда блокирует текущий print/fax диалог

- `src/DocView.Presentation.Core/Printing/PrintViewModel.cs:61–73`: captured устанавливается до проверки workflow. Copies=0/пустой Printer → NotStarted/Invalid. После исправления полей SubmitAsync сразу выходит из-за captured; BeginReprint допускается только после Accepted.
- `src/DocView.Presentation.Core/Fax/FaxViewModel.cs`, SendAsync: sendCapture также устанавливается до IsValid; пустой FaxNumber → NotStarted/Invalid. Исправление номера и повтор ничего не делают; пути сброса нет, Refresh/Select sendCapture не снимают.
- Оба окна показывают рабочие поля/команды, но исправить обычный отказ в текущем окне невозможно.
- Нужен явный переход редактирование→новый intent только после доказанного NotStarted и завершённого cleanup. Unknown сохраняет исходный capture и допускает только reconciliation; Accepted-print только явный Reprint. Не ослаблять существующие защиты от повторной отправки.
- Проверки через реальные VM: invalid→исправление→один submit; Denied/preparation refusal→допустимое исправление; Unknown→редактирование/повтор не отправляет; Accepted→обычный повтор не отправляет.

## A1518-R3 — P2: потерянное пробуждение после overflow очереди файловых событий

- `src/DocView.Infrastructure/Acquisition/DirectoryIncomingFileSource.cs:111–117,180–183`: rescan проверяется только перед дренированием channel. TryWrite при заполнении выставляет rescan=1, но не гарантирует последующее пробуждение.
- Детерминированное расписание: consumer вошёл в цикл и проверил rescan=0; остановлен после первого yield; producer заполняет 256 мест и переполняет очередь (событие отброшено, rescan=1); consumer дренирует всё; новых событий больше нет. Следующий WaitToReadAsync ждёт пустой channel, хотя rescan=1. RescanRequired не доставляется до постороннего следующего события.
- Существующий overflow-тест сначала создаёт 350 файлов, затем начинает чтение; он не проверяет переполнение во время активного drain.
- Исправить согласование coalesced rescan и пробуждения reader, сохранив bounded memory и отсутствие polling. Не заменять канал неограниченной очередью.
- Регрессия с управляемыми барьерами/сигналами, без случайных Task.Delay для попадания в гонку: overflow во время drain, producer остановлен, rescan всё равно получен. Проверить cancel/dispose и отсутствие busy loop.

## Решение о следующем задании

А получает [A-B15-B18-R1](../tasks/agent-a-b15-b18-review-fixes-2026-10-07.md) в существующей ветке. Переход на **Document Image Editor Performance Boost Audit** отложен до проверки исправлений координатором, как требует условие пользователя «если всё нормально».

Б продолжает свой B13/B14 и подготовку wiring. Если исходный A SHA уже слит локально — сохранить историю, не reset/revert; итоговый handoff обязан включать исправленный точный A SHA. Не объявлять текущий результат A принятым и не выпускать в integration до закрытия этих замечаний.

Отдельные честно названные остатки не считать этими дефектами: shared wiring/finished-borrow у Б; real EWS, driver/UDC/EForm, scanner/fax/network adapters ещё не приняты. B15–B18 не Completed; синтетический PDF с intent labels не доказывает fidelity реального документа. Guard438ee53 и cache OFF остаются без изменений.
