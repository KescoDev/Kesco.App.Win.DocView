# A-DEV-06 — единый correction batch A06-R1/R2

Основание: [review](../audits/agent-a-search-workflow-review-2026-10-07.md) candidate `4b3341d1f833817c54f750d2b3ea510b44bc2981`, source `58ff295fa9f03894bbc690ddfb5528dd29439559`.
Это продолжение текущего пакета, не новый восьмичасовой этап и не разрешение production/runtime acceptance.

1. **A06-R1:** в A-owned MainWindow.OpenSharedMembershipAsync восстановить состояние owner при faulted ShowAsync/CloseOwnedAsync. Безусловно освободить только captured view reference и обновить UI; наблюдать ошибку cleanup; сохранить NeedsRefresh/uncertain outcome. Нельзя автоматически повторять DB write. Проверить аналогичные A-owned потребители нового faulting completion.
2. **A06-R2:** связать обычный user-close и owner-close DocumentWorkWindow с одним наблюдаемым lifetime task. FoundSearchWindow сейчас очищает references на Closed без наблюдения shutdown.Completion; MainWindow повторно Dispose модели не заменяет наблюдение adapter outcome. Наблюдать actual Closed + drain + failure, сохранить refresh requirement, освободить ссылки при любом outcome. Не создавать необработанный async-void и не запускать второй независимый cleanup.
3. В рамках этого адаптера детерминированно проверить закрытие FolderNameWindow во время ожидаемого FinishAsync: не пропустить уже произошедший Closed и не зависнуть/повторно Close закрытое окно. Это проверка риска по source, не заявленное GUI воспроизведение. FolderNameWindow.cs и все30 B-reserved Views неизменны; общие B-контракты не расширять.
4. После исправления — focused regression: faulted shared-member close освобождает занятость и не теряет refresh; обычный document-work close с ошибкой cleanup наблюдается ровно один раз; owner-close присоединяется к тому же outcome; порядок Finish/Closed покрыт без случайных sleeps. Проверять реальные owner adapters/координацию, а не только повторить существующий SearchWindowShutdown test.
5. Один scoped build/affected regression, без нового unfiltered2170 и прежних GUI matrices. При реальном общем риске отдельно объяснить дополнительный gate. Docs-only не требуют runtime.
6. Connected synthetic search GUI уже executor-reported PASS на неизменном product `58ff295`; его не повторять. Для correction выполнить прежде всего детерминированные focused adapter tests. Новый GUI запускать только если изменённый owner-close путь нельзя подтвердить ими; кратко обосновать, использовать тот же lease/preflight/finite supervisor/actual exits. Не ослаблять inventory/lease/ACL и не управлять чужими процессами.
7. Опубликовать correction commit и дополнение к docs/audits/agent-a-search-workflow-handoff.md / receipt с точными source/test/tool/report SHA, actual results и remaining limitations; ordinary push только codex/agent-a-development. Существующие private receipts и untracked work сохранить. Передавать сырые command lines/персональные данные в Git не нужно.

Ownership revision8 сохраняется. Изменения только в A-owned code/tests и собственных tools/validation/search-workflow/**; coordinator docs/whitelist не редактировать. Б продолжает B-UI-05.
BUI04-A-CLOSE-01 закрыт source review; новый код А не передан Б и не интегрирован.
После единого correction handoff — review текущего пакета, без самостоятельного запуска нового этапа.


## Статус после evidence checkpoint `1acd232d2c5ded91a351d108cb96aa3bf11ac7e4`

Диагностика стенда и synthetic GUI сохранены в [checkpoint review](../audits/agent-a-search-evidence-checkpoint-review-2026-10-07.md), но product/test source после coordinator review не менялся. Поэтому A06-R1/R2 остаются активны. Не продолжать host/focus исследование в рамках этого correction без нового установленного product finding; перейти к пунктам1–5 выше. Успешные portable/connected receipts не повторять.
