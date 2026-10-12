# Merge INCIDENT-48 — проверка координатора, 12.10.2026

## Решение и точные версии

По прямому поручению пользователя 12.10.2026 13:15 МСК merge выполнен **несмотря на незавершённые задания**.
Статус: **MERGED_PARTIAL / NON_GUI_POSTMERGE_VALIDATION_PENDING**. Это не production acceptance и не закрытие INCIDENT-48/revision47.

- Integration до merge: 0bc6f6a351301a10ca8734d5de511b43cceeee89.
- А: 27dcf19ee2535faf8cec56d0e73108db272dea06; product f0da9b068d33957b8f4ba71022450195f45990a2.
- Б: 986ae8bf1aa81d2a199ba7a2b9f97bf6c2f67f12; diagnostics ca4c03ab1ab5dd82693d1ba910889fe14e6b11cd; external files a05c6e77e95ddcbc16e5388ba3a15d7616c1b08d.
- Merge: **a5a30042281f5bee84a4ed264a7a8f772d6e0204**.
- Tree: **97ecf5cece5d00b59d8cecbd52a2ca722fde8c00**.
- Ветка: **codex/docview-rewrite**.
- Оба agent HEAD — родители merge; прежний integration является предком А. История не переписана.

## Что проверено координатором

Проверены опубликованные handoff, source diffs, наборы файлов и пересечения. А: 87 changed files; Б: 46 файлов от общего предка, из них 3 coordinator docs уже идентичны integration; в union внесены 43 записи Б.
Два разных изменения одного файла: MainWindow.cs и MainWindow.Layout.cs. Выполнен трёхсторонний merge без конфликтов: сохранены read-state glyph/tree header/новые save captions А и external-file lifecycle/menu/navigation Б. Остальные blob внесены по точным SHA, без повторного переписывания исходников.
Полное ожидаемое объединённое дерево сверено с опубликованным tree: **4481 leaf entries, 0 несовпадений**.
Protected host остаётся blob **abf9a00dd0f61be53ee2f8530d805368d6b83e76**; submodules и main не изменялись. Повторная проверка перед созданием merge подтвердила неизменность всех трёх исходных refs.

Координатор не запускал Windows/.NET сборки, worker и GUI. .NET SDK в текущем окружении координатора отсутствует. Результаты ниже принадлежат агентам и их исходным версиям, не являются тестированием нового merge.

## Принятый объём и пределы evidence

А: controlled fixes UI crash path, PDF preparation/staging, DB form URLs/cookie-only Legacy selector, search activation, legacy tree icons, compact pager, counted DB cursor. Отчёт: 165 focused tests PASS. Исходное пользовательское падение и PDF save failure не воспроизведены; actual native archive write/reopen и remote domain forms не доказаны. Финальный Focus3 не получил foreground; это не PASS всей focus matrix. Browser protocol изменён: собирать и поставлять согласованный комплект host/contracts/client, не подменять один LegacyHost.
Б: typed bounded TIFF/Wang/integrity/stamp diagnostics, реальные workers Managed/Native по 12 checks PASS; исходные пять проблемных изображений недоступны. Внешние файлы перенесены в основной полный редактор, Shared.Roots скрыты. External-file proof: 24/24 на каждом backend по отчёту; portable tests 88 PASS, 9 SKIP. Это отдельный synthetic/owned proof, не реальный archive save и не полная fidelity matrix.

## Замечания и незавершённое

| ID | Статус | Содержание / следующее действие |
| --- | --- | --- |
| M48-01 | SOURCE_CONFIRMED_INTEGRATION_GAP | Новый ArchiveTreeHeader А не распознаёт LocalFileNavigationNode Б: converter попадает в default и возвращает UnsetValue. Caption есть, icon mapping новых file/directory nodes отсутствует. А проверить и минимально согласовать при postmerge source review; без запуска окон. |
| M48-02 | NON_GUI_INTEGRATION_REVIEW_REQUIRED | Совместный lifecycle внешнего редактора, main preview guard, close/cancel и новые save captions необходимо проверить по исходникам/portable tests. Факт отсутствия текстовых конфликтов не доказывает правильное поведение. Save текущего local draft не подключён и не должен называться реализованным. |
| INC48-STAMP-TRANSPORT | PREEXISTING_SOURCE_CONFIRMED_OPEN | EditingWorkerTransport.StampComposition.cs возвращает frame.SourceEvidence после композиции; DocumentStampOverlayService его отвергает. Это подтверждённое противоречие существующего контракта, не новая merge regression. Нужен отдельный причинный fix + actual compositor regression; сейчас сохранить в backlog. |
| INC48-STAMP-DIAGNOSTICS | OPEN | Typed stage/layer diagnostic для native StampCompositionReply ещё не проведён через IPC. |
| REPLACEMENT47 | DECISION_REQUIRED_INCOMPLETE | Три native replacement пути остаются refused. А документировал отсутствие atomic/CAS guarantee исходного RPC; предлагается явное решение ADR0007, но этим merge оно не принято. Копирование/сообщение об отказе не является заменой. |
| INC48-REAL-CASES | NOT_REPRODUCED | Старое падение/PDF failure, TIFF 11183/11300/11303/11389/11671 и exact пользовательская сборка не подтверждены. Решать по новым логам/доступным данным; не выдумывать файлы. |
| FORMS/CURSOR/FOCUS | PARTIAL_ACCEPTANCE | Реальный remote domain/IWA/form save, representative DB mutation/compound cursor, полная focus/DPI/navigation GUI матрица остаются открыты. В текущем задании GUI запрещён, эти gates не закрывать. |
| FIDELITY47 | INCOMPLETE | Full baseline fidelity/displayed-pixel/roundtrip/output-fault/toolkit validation не завершена. |
| LOCAL-FILE-SAVE | NOT_IMPLEMENTED_IN_EXTERNAL_EDITOR | Новый local editor имеет Cancel/Discard. Save draft в архив/файл не подключён; каталог содержит явно открытые файлы, не полный directory scan. |
| SEPARATE-LOGGING-BRANCH | NOT_IMPORTED | Отмеченные А codex/rewrite 7bec2b23/274cbefe не входят в эти два handoff; автоматически не импортированы. |

Новый локальный file-open не добавляет DB dispatch; annotation author/stamp/signature readers продолжают зависеть от общего executor А. В postmerge проверить source coverage DB activity и жизненный цикл reader/transaction/disposal. Показ курсора пользователю без GUI не считается проверенным.

## Следующий этап

А — [A-POSTMERGE-INC48-NOGUI](../../tasks/agent-a-postmerge-incident48-nogui-2026-10-12.md), непосредственно в codex/docview-rewrite.
Б — WAIT_POSTMERGE_INC48, без новых правок до следующего назначения. Факсы и close122 по-прежнему отложены.
