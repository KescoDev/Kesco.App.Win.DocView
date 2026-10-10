# Coordinator acceptance — MERGE-ONLY-08, 10.10.2026

**ACCEPTED_PASS_MERGE_ONLY**, remaining merge defects **0**. Проверен опубликованный handoff А **ecb5ffbf9990fbf7b1323de16eba82822ac825bb**, tree **1bee05ebe4f6d19a1485b954a4fd8a244172b0b1**. Это приёмка объединения и его affected evidence, не full production/B20 acceptance.

## Независимо проверено координатором

- Полные recursive Git trees product b35ed189fd7991d36eb6283d4ec27cf24937a6b3 и report head:1617 src/tests blob entries совпадают; source/tests product после merge не менялись. Удалённых файлов нет.
- Относительно assignment6505902f8a7124a29799269b671d3a89629f96a2 изменены только7 validation/report файлов. Патчи просмотрены: loaded Core hashes в3 существующих receipts, literal EN/ET assertions и bounded binary-pinned wrapper. Product corrections отсутствуют.
- Validation commit0a3210c08d22e1ce8d04d0ccb4454762a85426ce, tree d570018d41a6a6a3554dd9f16c0b804bb4644118. Report commit добавляет отчёт; не представляет новый product.
- Markdown и JSON согласованы по tested source,43 unique unit tests,7copy cases,74desktop assertion entries/68 unique names и36fax assertion names. Unit tests и GUI assertions не суммируются.
- Начальный format timeout сохранён как harness failure; последующий folder-only format/verify успешен по отчёту. Нет приписанного этому product fix.

## Доказательства А, без повторного Windows-прогона координатором

Release WPF,3proof builds,Debug ImagingWorker:0warnings/errors. Unit43passed/0failed/0skipped;5existing test compilation warnings. Actual copy/desktop/fax proofs сообщают успех на общей WPF/Core сборке; loaded hashes совпадают.

WPF SHA25611926FB2C15253E9E39FDE05AF14D807ECA27995D9F943C141EA1CFCE1D55EA2.
Core SHA2568FDFEEAFBA4443B42081E61C10021A007819BBC21786AC9BB75DFA26671AD450.

8owned invocations:7final success+1first format timeout; все8whole-tree/pipes/mutex returned. Final runtime0own windows/0forced cleanup. Private TEMP/TRX/PNG originals координатор здесь не открывал; проверены опубликованные metadata/hashes и source diff, а не независимая runtime reproduction. Реальных SQL/device/external effects и новой публикации не заявлено.

Факсовая проверка в этом историческом handoff уже выполнена до нового указания пользователя; продолжения факсов этим решением нет.

## Решение и следующие задачи

MERGE-ONLY-08 завершён; временное право А на integration push окончено. Две новые ветки от ecb5ffbf9990fbf7b1323de16eba82822ac825bb получают revision35 tasks: А вся оставшаяся доступная нефаксовая логика, Б legacy UI/forms/buttons. [План](../../tasks/non-fax-logic-ui-plan-2026-10-10.md).

**Все факсы остановлены по указанию пользователя. C08-I1 меняет OPEN_PLANNED на USER_DEFERRED_FAX_UNTIL_NON_FAX_COMPLETE.** Existing code сохраняется; Program wiring/send/recipient/UI/localization/targeted tests не назначены.

ADR0007 overwrite, HTML renderer decision/source и реальные domain/operator/SQL2008R2/Report/EWS/device/publication gates сохраняются отдельно. Новый A ledger сверит устаревшие registry statuses с последующей реализацией; старые BGA OPEN не доказательство отсутствия уже merged code. Общая visual acceptance остаётся открытой, это задача Б.
