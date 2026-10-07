# A-B15-B18-01 — почта, печать, acquisition и факсы одним пакетом

ACTIVE. Ветка codex/agent-a-b15-b18. [База, контракты, ownership и публикация](parallel-b13-b18-2026-10-07.md) обязательны и выше старого WAITING_FOR_B. Не ждать отдельной команды после B15/B16/B17. Б отвечает за B13/B14 и shared composition; не менять его файлы.

## Сначала
Прочитать разделы B15–B18 docs/migration-agent-plan.md, L15–L18 docs/legacy-business-analysis.md, соответствующие command/context карты, DIV, AGENTS и testing/stand-data. Сверить фактический код с реестром: Planned не доказывает отсутствия всех заготовок. Краткая матрица source→правила/SQL→use case→UI→проверка в docs/features/b15-b18/implementation.md; не превращать её в отдельный этап ожидания.

## B15 — EWS/почта
1. Реализовать составление письма, sender/recipients/subject/body, выбранные вложения и lazy conversation/Mails context по исходным CreateEmailControl/LogEmailDALC/EWS subscriptions. EWS 2010/2013 учитываются; Graph не подставлять вместо существующего server contract.
2. Изолировать IMailTransport, MailDraft, attachment ownership и send receipt; подготовить все разрешённые вложения до send, один send intent, Accepted/Unknown и reconciliation без автоматического повторного письма.
3. Повторно проверить именно Email rights перед отправкой; Download permissions не подменяют их. Удержать B14 source lease до окончания передачи. Ошибка подготовки не отправляет частичное письмо.
4. Cancellation/reconnect/subscription ownership/duplicate event и lazy paging. Reply/forward/senddocs IPC/fax resend только где подтверждены legacy. Внешнее изменение primary address не выполнять на стенде; нужен установленный контракт и отдельное разрешение.
5. GUI compose/cancel/receipt/unknown и история переписки; детерминированный fake. Реальный send только выделенным явно разрешённым test mailbox/адресатам, не произвольным получателям.

## B16 — печать, формы и возврат
6. PrintRequest страниц/порядка/копий/масштаба/полей/annotations/формы; preview/settings lazy, IPrintAdapter с job ID/Submitted/Unknown/cancel. Submitted не значит физически напечатано.
7. Использовать общий bounded output preparation, собственные Print rights/audit. Драйвер/COM не блокирует UI; Windows apartment/lifetime и конечный supervisor.
8. По legacy реализовать UDC output filename/metadata/callback validation, duplicate guard, Return/Reprint и сохранение через B13. Неподтверждённый UDC или EForm rendering не заменять выдуманным API.
9. PDF24/симулятор — отдельная capability, не доказательство UDC. GUI preview→fake print→return; открыть полученный файл независимо, проверить порядок/annotations и освобождение ресурса.

## B17 — приём файлов/сканирование
10. IIncomingFileSource: lazy directory enumeration и identity/version, readiness файла, busy/rename/delete, watcher overflow bounded rescan, dedup. Scan metadata/date по source, не путать с filesystem date.
11. SystemFolder/Scaner list/preview, captured target, multi-select, import через B13. Новое сканирование и add-to-current различать; signed target restrictions. Оригинал не удалять при failed/unknown/cancel save.
12. Scanner simulator выдаёт страницы/ошибки/cancel. Реальный scanner protocol только при подтверждённом оборудовании; незаполненные legacy handlers не считать готовой интеграцией.

## B18 — факсы
13. FaxIn/FaxOut/unsaved/spam/read/resend states, operator rights, lazy list/file locator при SQL/file рассогласовании и позднем появлении файла.
14. Properties/description/spam/read/forward через dedicated use cases с captured ID; duplicate UDP12 не повторяет effect. Сохранить DIV-010/021 и исходную save association/contact цепочку.
15. SaveFax через B13 с duplicate already-saved guard; mail resend через B15. Fax sender изолировать: submit/status/unknown/cancel limitations/audit; только simulator до подтверждённого server contract. Не звонить реальным номерам и не проверять master.dbo.sp_SendFax пробным вызовом.

## Проверки и завершение
Покрыть state/permissions/duplicate/accepted-response-lost/timeout/cancel и cleanup в целевых unit/contract/simulator tests после связной реализации. Для acquisition — incomplete/locked/overflow/cancel-after-N; для print — unknown/driver failure/malformed output; для fax — поздний файл/mixed rights/double save.
GUI по одному связному сценарию области с ключевыми negative cases, без полного исторического suite. Shared fixtures не менять параллельно с Б. Проверки через fakes явно отделить от B13/B14 connected paths и реальных устройств.
Завершить все независимые части даже при недоступном EWS/принтере/сканере/телефонии. Отдельно назвать отсутствующий контракт/доступ/оборудование и точную недоделку. Не писать blanket Completed.
Опубликовать docs/audits/agent-a-b15-b18-handoff.md и .json; feature docs и точный integration-request с фабриками, вызовами startup/menu и требуемыми ссылками/пакетами. Б обязан применить shared wiring при локальном объединении; А не скрывает отсутствие подключённого native пути.
Обычный push HEAD:refs/heads/codex/agent-a-b15-b18. Передать Б exact SHA в handoff, затем дождаться интеграционных замечаний. Не брать B13/B14 и не продолжать IE-реализацию.
