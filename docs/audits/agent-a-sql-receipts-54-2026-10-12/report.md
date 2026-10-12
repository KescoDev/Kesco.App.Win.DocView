# A54 — независимые SQL-подтверждения после записи

Статус: **IMPLEMENTED_AND_CONTROLLED_VALIDATED; READY_FOR_SCOPED_REVIEW**.
Ветка: `codex/agent-a-forms-ui-2026-10-12`.
Основание: task commit `6c2750ec8392cfbb828849528e29a073ae4320d4`, [задание](../../tasks/agent-a-sql-receipts-54-2026-10-12.md), [18 исходных кандидатов](input-inventory.json).

Product: `39501501be6a4366bd685b50f2fabe0b422a4efb`.
Tree: `e2acb3735fb2ac0fad3d5a0e2bbbda65caf83e60`.
Группы: `06e4f728` folders/catalog; `a120cfa2` properties/signatures/links; `39501501` non-fax/native и регрессии.
Принятый A53 pin `7bbb304cf63c0959a4eda119d3ebc7adfe93745b` сохранён отдельно: A54 не является новым gate ближайшего A53+B54 merge.

У 12 чистых SQL-подтверждений удалён независимый CTS10s: запросы получают `CancellationToken.None` и используют timeout общей SQL-границы. Их прежняя независимость от поздней отмены пользователя сохранена. До dispatch и между отдельными writes действуют прежние caller/owner tokens. Нового CommandTimeout или локального120s нет.

Два смешанных подтверждения native теперь сначала выполняют SQL с независимым token, проверяют postconditions, затем запускают отдельный CTS15s для сохранения Confirmed в локальном журнале. У `NativeArchiveMutationBoundary.OwnedAsync` сохранён бюджет2min для gate/non-SQL работы; `DatabaseAwareDeadline` позволяет общей SQL-границе приостанавливать этот бюджет. Caller/lifetime cancellation и drain pending tasks сохранены; поздняя отмена не стирает нормальный подтверждённый ответ.

Фактический journal backend: `NativeDocumentSaveDesktop.EnsureRuntime` передаёт обоим boundary один `ProcessDocumentSaveJournal`. Он сохраняет private recovery через filesystem/image-worker IPC, с собственным конечным IO budget. Поэтому два abort/stop10s **оставлены**. Факс не изменён.

## Все 18 решений

Line относится к исходному inventory, не к новой нумерации. Исходный owner для receipt10/15 — независимый CTS после нормального write/RPC, без связи с caller. Для abort10 — независимый local journal CTS до SQL-dispatch. Для OwnedAsync — caller + lifetime + CTS2min. Подробные call chain, dispatch boundary и исходы также записаны в [report.json](report.json).

| № | Файл : исходная строка / метод | Решение и неуспех |
|---|---|---|
| 1 | SharedFolderStore.Memberships:65 / ChangeOriginalMembershipsAsync | SQL10s → central; после нормального per-document response проверить Present. Ошибка сохраняет MayHaveCommitted/ConfirmedCount, следующая запись не начинается. |
| 2 | SharedFolderStore.Grants:90 / EditOriginalAsync | Individual SQL10s → central; проверить ID/access/actor. Ошибка сохраняет verified prefix. |
| 3 | SharedFolderStore.Grants:97 / EditOriginalAsync | Final SQL10s → central; после всех ответов проверяется полная серия даже при позднем cancel. Нет выдуманного полного success при отказе. |
| 4 | FolderRuleStore.OriginalCrud:40 / SaveOriginalAsync | SQL10s → central; candidate ID не равен доказательству trigger success: нужна полная rule/actor receipt. Отказ → MayHaveChangedRules. |
| 5 | FolderRuleStore.OriginalCrud:79 / DeleteOriginalAsync | Per-delete SQL10s → central; authorized absence после нормального response. Ошибка не увеличивает VerifiedDeleted и останавливает следующую запись. |
| 6 | FolderRuleStore.OriginalCrud:84 / DeleteOriginalAsync | Final SQL10s → central; отказ финального snapshot сохраняет уже подтверждённый счётчик. |
| 7 | CatalogStore.OriginalResolve:46 / OriginalFullPathAsync | SQL10s → central; после полного RPC return проверяются фактические настройки/actor. Ошибка → CommitOutcomeUnknown; RPC не повторяется. |
| 8 | Signatures.SqlDocumentSignatureStore:189 / ReadReceiptAsync | SQL10s → central для ordinary и financial receipt. Отказ → MayHaveCommitted; ранее подтверждённый financial prefix сохраняется. |
| 9 | DocumentProperties.SqlDocumentPropertyStore:133 / ObserveAsync | SQL10s → central для metadata и persons. Отказ → MayHaveCommitted/ConfirmedSteps; поздний cancel останавливает следующий write, а не подтверждение уже выполненного. |
| 10 | DocumentSave.SqlDocumentSaveFinalizationStore:40 / SetPersonsAsync | Non-fax SQL10s → central; normal response + exact authorized persons/metadata/signatures. InvalidReceipt/exception не завершают финализацию. |
| 11 | тот же файл:78 / EnsureLinkAsync | Non-fax SQL10s → central для confirmed LinkExists и Current. Ошибка не превращается в успешный finalization step. |
| 12 | тот же файл:120 / AssociateFaxAsync | **USER_DEFERRED_FAX**, CTS10s и весь suffix начиная с метода не изменены. |
| 13 | DocumentLinks.SqlDocumentLinkStore:69 / AddAsync | SQL10s → central; actual RPC ID проверяется через authorized relation. Отказ → MayHaveCommitted, без replay. |
| 14 | NativeArchiveMutationBoundary:67 / ExecuteCoreAsync abort | **RETAINED_LOCAL_IO_10S**; только Aborted journal, SQL-write ещё не начат. Отказ не создаёт durable Aborted. |
| 15 | NativeArchiveMutationBoundary:76 / ExecuteCoreAsync receipt | **SPLIT_SQL_AND_LOCAL_IO**: независимый SQL, проверка exact postconditions, затем Confirmed journal15s. Ошибка SQL/IO → Unknown; DispatchIntent остаётся non-replayable. |
| 16 | NativeArchiveMutationBoundary:132 / OwnedAsync | **DATABASE_AWARE_NON_SQL_2MIN**; сохраняет linked caller/lifetime, очередь/gate/pending drain. SQL suspension — только frozen helper/API, не новый executor. |
| 17 | NativeImageDeletionBoundary:65 / DeleteImageOnceAsync abort | **RETAINED_LOCAL_IO_10S**; Aborted filesystem journal. На отказе gate освобождается в finally, fictitious durable receipt нет. |
| 18 | NativeImageDeletionBoundary:76 / DeleteImageOnceAsync receipt | **SPLIT_SQL_AND_LOCAL_IO**: независимая SQL-revision, validated proof, затем Confirmed journal15s. Отказ → OutcomeUnknown; DispatchIntent сохраняется. |

## Проверки точного product tree

- **131/131 PASS**, failures0, skipped0: **36 новых A54** +95 related existing. Controlled executor использует `SuspendForDatabase` и модельные35s; actual store/repository receipt tokens проверены как независимые. Это модель, а не реальное SQL120s acceptance.
- Все смысловые SQL-пути: memberships, individual/final grants, rule save/per-delete/final-delete, catalog RPC/session, metadata/persons, signature ordinary/financial-prefix, general-link, non-fax persons/link, native document/form/merge/image deletion.
- Late cancel после нормального write сохраняет actual identity/receipt. Pre-canceled rule save даёт writes0/receipts0. Existing native/other guards также проверены без новых прав fake server.
- Sequential delete: normal writes3/receipts4/deleted3; second receipt failure writes2/confirmed1; cancel после первого response writes1/confirmed1; final receipt failure writes3/confirmed3 и typed uncertainty. Metadata+persons late cancel: только metadata write1, receipt1, confirmed Metadata; финансовый префикс: write1/receipt1/confirmed financial1, signature delete0.
- Receipt/response failures не повторяют dispatch. Native SQL failure сохраняет DispatchIntent и writes1 при повторном входе/recovery. Existing journal failure также оставляет intent без durable success.
- Реальное ожидание на зависшем controlled local journal: abort10s (оба boundary) и Confirmed15s (archive) конечны. После отказа нет fictitious durable phase; owner drains и image gate освобождается. Отдельный owner-close test ждёт независимое подтверждение и затем завершает pending task.
- `Forms50.Proof` с WPF project references и `DocView.Browser.Host`: обе Release сборки успешны, errors0; соответственно3 и0 warnings. Test build включает imaging worker; два existing private worker journal сценария прошли.
- Git diff review: SQL-тексты, все C# string literals десяти product files, параметры/их порядок, statements/procedures/transaction boundaries неизменны. Полный suffix от AssociateFaxAsync до конца файла совпадает с task HEAD после нормализации CRLF. `git diff --check` PASS.
- Frozen index blobs сохранены: DatabaseAwareDeadline `966cc3136a6c3f035500450e807e2a56a926107d`; protected DocumentEditingHostService `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. Host проверен **только index metadata**, без чтения/хэширования содержимого.
- Finite owned supervision: tests43/build13 observed own processes, normal exit0, whole tree proven, pipes drained, forced cleanup=false. Оба уникальных Local mutex возвращены в finally. Чужие процессы/данные не затронуты.

Точный filter/aggregate и счётчики — в report.json. Raw TRX/stdout/private worker evidence остаются в собственной TEMP invocation `docview-a54-471c6a2d9a6440f28bb0f9fc5f864af3` (`focused3`, `build`). Первая попытка остановилась на четырёх ошибках имён DTO в новом test fixture; вторая обнаружила неверное имя Finalize.Current в четырёх fixture cases. Исправлены только fixtures, финальный прогон полный для указанного filter. Обе ранние попытки также нормально завершили собственные деревья; partial runs не считаются PASS.

## Остатки и handoff координатору

A54 implementation/controlled validation завершены; обязательных независимых source edits не осталось. Требуются отдельный scoped review/merge A54 и проверка общей SQL executor policy/suspension после интеграции Б. B executor не переносился: standalone A checkout не доказывает реальный central120s. SQL2008R2/реальный домен и production acceptance этим отчётом не закрыты. `USER_DEFERRED_FAX`, paused close122 и protected host сохранены; no full suite/GUI/corpus/soak/реальных DB mutations. Production allow-list/defaults, registry, deployment и публикация не менялись.

Обычный push только собственной A ветки; после report — stop review. Integration/main и moving B refs не merge. Untracked пользовательские файлы и `tools/validation/merge-only-09/` сохранены.
