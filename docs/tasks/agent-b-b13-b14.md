# B-B13-B14-01 — завершение сохранения и экспорта одним пакетом

ACTIVE вместе с MERGE-VAL-03 scoped. Ветка codex/agent-b-b13-b14. [Порядок, локальный merge, контракты и ownership](parallel-b13-b18-2026-10-07.md).
Сначала закончить узкую проверку исходного merge; затем без нового назначения выполнить весь доступный остаток B13/B14. При дефекте — исправить адресно, проверить regression и продолжить, не повторять полный suite.

## Исходная точка
Прочитать B13/B14 docs/migration-agent-plan.md, L13/L14 legacy-business-analysis, document-save-progress.md, ADR0007, document-save/архивные mutation assignments и B14 planning/disk/filesystem integration-guide. Сопоставить их с текущим кодом и более новыми B13-FBR/B14 release evidence/admission handoffs: старое утверждение «borrow seam отсутствует» не считать актуальным, если seam уже реализован.
В docs/features/b13-b14/implementation.md сделать краткую фактическую матрицу: готово и переиспользуется / реализовать / подключить / проверить / внешний контракт недоступен. Исторические 2169/2220 PASS не текущая приёмка всех сценариев.

## B13
1. Довести все подтверждённые маршруты: new document/image/version, replacement, EForm/printed form, main image, copy, SavePart/remainder. Существующие работающие routes не переписывать.
2. Полная capture/review type/name/date/person/country/template/signed/printed/local/fax validation; независимая конверсия к TIFF/PDF с проверкой bytes/page count, без пустой DB-записи при cancel.
3. Сохранить phase protocol client temp→archive temp→DB/server file→metadata/links/persons→follow-ups. У каждого effect receipt/владелец/точка commit; timeout после dispatch не означает NotStarted.
4. Подключить исходные work/message/open/CreateEForm follow-ups ровно после подтверждённого save; late failure виден отдельно, без повторного save/message. Не передавать simulator IDs native B04/B06/B11.
5. Merge документов: surviving ID, preview переносимых связей/изображений/memberships/messages/signatures, права обоих и conflicts. Document/image/form delete — отдельные captured targets/подтверждения и исходные server effects.
6. Native master/file CAS/merge/delete только при найденном реальном legacy SQL/file contract. Отсутствующая sp_Delete_Документ не заменяется придуманной процедурой/новым SQL workflow. Выполнить всю достоверно реализуемую логику/симуляцию/UI, оставшееся обозначить точным gate, а не остановить пакет целиком.
7. Recovery после cancel/lost response/crash: exact identity, committed/partial/unknown, сохранность originals, явный reconciliation без replay. Fresh-process recovery внедрять лишь с достоверной authority/identity; имя/размер файла не даёт владение. Не обещать общей SQL+FS атомарности.

## B14
8. Соединить существующие OutputSelection/Plan/Review, реальный finished artifact borrow, release facts и DiskOutputWorkflow с UI; публичные B13/B14 signatures сохранять совместимыми для А.
9. Выбор документов/версий/порядка/страниц/fragment/annotations/stamps, explicit reason/names, SavePart/Selected/linked/local. Архивные Download rights и fresh revision/availability проверять непосредственно перед выпуском, не по старому capture.
10. Реальный LogDownload до mark/output и только исходные пять client targets; server-owned employee/time не писать от клиента. Local output не получает фиктивный archive audit. Реальные stamp/annotation bytes и повторное открытие результата проверить отдельно от DTO.
11. Native local publisher reuse: CopyName для download по source, не подменять editor Replace/YesNo. Политики коллизий расширять только после source/DIV. Partial batch receipt, cancel, busy/cleanup quarantine, no overwrite чужого файла и no replay Unknown.
12. Зафиксированные ограничения local NTFS/UNC/cloud/removable/long paths/ancestor replacement не объявлять закрытыми без реализации и проверки конкретного capability. Реализовать подтверждённый доступный backend; неизвестный/неподдерживаемый явно отказать.
13. Сохранение output settings — отдельный use case, без автоматической отправки. Email/Print А получают совместимый preparation bridge с собственными rights/audit, не вызывают Download как разрешение другого transport.
14. Реальное UI подключение B13/B14 в shared composition принадлежит Б. После публикации А локально merge его exact SHA и подключить все B15–B18 factories/menus/startup из handoff. Не оставлять основные команды только в test harness.

## Проверки
Точечные regression сохранности: rights revoke/stale/cancel/duplicate/phase loss/recovery, merge/delete captured target, original hash, partial batch/collision/locked target/cleanup. Native actual-worker TIFF/PDF и небольшой репрезентативный большой документ — bounded memory/streaming, без искусственного заполнения общего диска.
Короткие GUI: save→open→subset/remainder→recovery; merge/delete confirmed target; selected export→denied/collision/partial receipt. Local/UNC только для реально изменённого backend. После fixes повтор только связанных cases. FullTests/unfiltered suite и вся историческая GUI-матрица не назначены.
B13.01/B13.02/B14.01 реестра обновлять по фактам. Общий legacy-divergences.md единственный; исходные server-visible SQL patterns не менять под видом DIV. Записать A proposals до реализации соответствующего отклонения.

## Итог
docs/audits/agent-b-b13-b14-handoff.md и .json: exact source, B13/B14 coverage, scoped checks/results, known failures/unavailable, shared contract changes, integrity/exit/cleanup, runtime против simulation.
После локального объединения A/B — docs/audits/agent-b-b13-b18-integration.md с обеими parent SHA, списком конфликтов и решений, проверенными стыками. Сохранить Guard authority438ee53 и поздние совместимые fixes; не массовый ours/theirs.
Обычный push только codex/agent-b-b13-b14. Координатор затем review и integration; main/production не активировать.
