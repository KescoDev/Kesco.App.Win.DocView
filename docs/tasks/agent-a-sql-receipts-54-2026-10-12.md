# A54 — надёжное подтверждение результата после записи
Поручение пользователя:12.10.2026 21:18 МСК, занять А независимой работой параллельно Б54.
Ветка **codex/agent-a-forms-ui-2026-10-12**, продолжить свой HEAD578ea5f38cadbd337bf2a81f2a8599b4c5de132c.
**А ACTIVE; прежний WAIT_FOR_B54_REVIEW снят для этого пакета.** Принятый A53 product163514b5b4c9db5a98e64b1cae64be842ade959f и report pin7bbb304cf63c0959a4eda119d3ebc7adfe93745b сохраняются отдельно.

## Цель и граница
Закрыть оставленные A53 REVIEW_REQUIRED_SQL_RECEIPT_OWNER:18 объявлений в10 физических файлах. Это кандидаты для анализа, не18 автоматически доказанных defects. После успешного write старый receipt/observation10–15s может оборвать SQL раньше единого command timeout и оставить приложению неподтверждённый результат.
Задача: корректно дождаться подтверждения либо сохранить честный неопределённый исход. Не повторять запись автоматически и не показывать ложный success. Не начинать общий новый аудит всех329 строк.

## Исключительное владение А на этот цикл
Разрешены минимальные edits ниже только для cancellation/deadline/receipt correctness, comments и непосредственно относящихся regression tests:
- src/DocView.Persistence.SqlServer/SqlSharedFolderStore/SqlSharedFolderStore.Memberships.cs
- src/DocView.Persistence.SqlServer/SqlSharedFolderStore/SqlSharedFolderStore.Grants.cs
- src/DocView.Persistence.SqlServer/SqlFolderRuleStore/SqlFolderRuleStore.OriginalCrud.cs
- src/DocView.Persistence.SqlServer/SqlCatalogStore/SqlCatalogStore.OriginalResolve.cs
- src/DocView.Persistence.SqlServer/Signatures/SqlDocumentSignatureStore.cs
- src/DocView.Persistence.SqlServer/DocumentProperties/SqlDocumentPropertyStore.cs
- src/DocView.Persistence.SqlServer/DocumentSave/SqlDocumentSaveFinalizationStore.cs
- src/DocView.Persistence.SqlServer/DocumentLinks/SqlDocumentLinkStore.cs
- src/DocView.Infrastructure/DocumentSave/NativeArchiveMutationBoundary.cs
- src/DocView.Infrastructure/DocumentSave/NativeImageDeletionBoundary.cs

В SqlDocumentSaveFinalizationStore разрешены **только non-fax SetPersonsAsync/EnsureLinkAsync и необходимая общая документация**; AssociateFaxAsync/ReadFaxImagesAsync и fax SQL не менять. Его строка inventory120 относится к fax и должна остаться USER_DEFERRED_FAX.
В NativeImageDeletionBoundary отдельный stop10s пишет journal: сначала определить фактический backend journal; если это только локальное хранилище, сохранять finite IO deadline. Нельзя считать SQL-bearing любую строку только потому, что она попала в список.
При общей helper зависимости вне whitelist — точный handoff; не менять чужую реализацию. Новые focused tests можно добавить в tests/DocView.Tests/SqlReceiptBudget54Tests.cs/узкие partial fixtures, существующие related persistence/mutation tests разрешены без ослабления assertions. B-owned thumbnail/editor/session tests не менять.

## Работа
1. Для каждого из18 entry points сопоставить call chain и реальный тип работы: SQL receipt, SQL+local journal, pure local cleanup, fax. Отразить метод, old budget, исходный cancellation owner, write-dispatched boundary и результат при неуспехе.
2. **CommandTimeout=120 остаётся только на общей границе SQL executor.** В сервисах/store/UI не добавлять120, локальный SQL default или CommandTimeout override. Frozen DatabaseAwareDeadline.cs уже есть в A; его реализацию/API не менять. Pure SQL confirmation использует central command policy; mixed route сохраняет отдельный non-SQL budget. Исправлять доказанное преждевременное auto-cancellation, не заменять все числа механически.
3. Сохранить принцип независимого подтверждения после dispatch. Поздний пользовательский cancel не должен стирать уже возвращённые IDs/effects или автоматически прерывать ранее независимый receipt. Не связывать его без разбора с уже отменённым token. До dispatch caller/owner cancellation действует как раньше. Cleanup/recovery остаются конечными по реальным фазам.
4. Не менять SQL-тексты, параметры, порядок statement/procedure, транзакционные границы, server-side validation/permissions/audit и legacy effects. Не добавлять повтор write, не считать SQL timeout доказательством rollback. При uncertain response/receipt/journal сохранить прежний fence и OutcomeUnknown/MayHaveCommitted/MayHaveChanged, не придумывать успех.
5. Исправить XML/comments про прежние ten-second receipts так, чтобы они описывали фактический новый контракт. Не менять DTO и хранение журналов ради удобства timeout fix.
6. Изолированные обычные commits по смысловым группам (например folders/catalog, properties/signatures/links, non-fax save/native receipts), затем report. Не переносить moving B source и не запускать чужие процессы.

## Целевые проверки
Controlled executor/repository/journal вместо production mutations. Для изменённых путей показать:
- receipt SQL35s в модели времени проходит старую границу10/15s при центральной политике; не ожидать реальные минуты в каждом тесте;
- success write → поздний cancel → confirmation не теряет подтверждённый результат; до write отмена не вызывает dispatch;
- write response unknown/timeout → нет автоматического повторного dispatch; receipt failure не превращает uncertain write в успешный или гарантированно отменённый;
- sequential delete/partial completion сохраняют confirmed count и не начинают следующую запись после отказа;
- journal/IO failure после подтверждения не создаёт выдуманный durable receipt; recovery/fence корректны;
- non-SQL cleanup и owner teardown конечны, ресурсы освобождаются на error/cancel.
Минимальные representative tests на каждую изменённую смысловую ветку, существующие related tests и build. Подтверждать actual call/token path, а не только новый helper. Central executor Б не входит в A checkout: controlled boundary с SuspendForDatabase отмечать именно controlled, не real SQL acceptance. Full/GUI/corpus/soak и реальные DB writes не нужны.

## Сдача и ближайший merge
Отчёт docs/audits/agent-a-sql-receipts-54-2026-10-12/report.md и report.json: product/tree,18-row disposition, изменённые paths/methods, test totals, write/receipt counters, remaining outside scope. Входной список: [receipt inventory](../audits/agent-a-sql-receipts-54-2026-10-12/input-inventory.json).
**A54 — отдельный follow-up, не новый автоматический gate ближайшего merge A53+B54.** Если Б готов раньше, координатор может объединить принятый A53 pin7bbb304cf63c0959a4eda119d3ebc7adfe93745b и reviewed B54, не захватывая незавершённый A54. A54 остаётся в своей ветке до отдельного review/merge; А сам не rebase/merge integration и не переносит рабочие изменения между ветками. Не выдавать частичный A54 за принятый пакет.
После готовности ordinary push и stop review. No force/reset/clean/rebase, integration/main/чужие refs read-only. Б работает только над thumbnail transient retry, эти10files ему на этот цикл не принадлежат. Факсы/close122 paused, protected DocumentEditingHostService не читать/менять; local/untracked/experiments сохранить. Публикация не запускает внешний агент.
