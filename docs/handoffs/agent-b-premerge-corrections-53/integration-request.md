# B53 — R53-02 exact handoff

Product **b2b49c042382938e54ecf095816426d684bca809**, tree **db39f2256eace69a80adbdd995b3e34a0d1d5c84**, branch `codex/agent-b-found-tiff-2026-10-12`. [Report](../../audits/agent-b-premerge-corrections-53-2026-10-12/report.md) и JSON: failing-before52 vs expected1, final79 tests/backend, actual DocumentEditorSurface negative route/backend. После review merge выполняет координатор; Б integration не изменяет.

Перенести implementation, включая additive EditingRequestResult.ThumbnailFailure / EditingThumbnailFailure, session classification, provider thumbnail typed refusal и persistent bounded core failure state. Failure — completion metadata, не view-state notification. Full-page renderer/cache/authority semantics прежние. Старое исправление viewer B52 не заменяет эти editor edits.

Frozen DatabaseAwareDeadline blob966cc3136a6c3f035500450e807e2a56a926107d не изменён. A SQL outer deadlines исправляются А53;120 остаётся central command timeout, не локальные defaults в UI. Frozen cursor imports и coordinator ownership сохраняются.

## Одна проверка совместимого пакета после merge

1. Зафиксировать объединённый product/tree и пересобрать согласованный WPF/worker/browser protocol-v2 package. Не смешивать прежние A/B outputs. R53-01 проверяется по A report отдельно.
2. Запустить **один** ранее описанный А48-page MainWindow/local-editor layout воспроизводитель с конечным supervisor и own PID/starttime/session cleanup. Эта B-ветка не содержит exact A desktop modifications; сейчас case не запускался. Статус POST_MERGE_SCOPED_VALIDATION_PENDING. Не объявлять исправленным по8-page probe.
3. В фазовом trace отметить archive/authority open, source preparation, main full render/annotations, первый thumbnail pump, resize layout/demand, last decode и close/drain. Использовать имеющиеся Application action-end/worker diagnostics вместе с2157 admission,2158 refusal,2159 pump elapsed/ExecuteDelta. Разделять wall-clock latency, actual thumbnail ExecuteCount, native library calls и process observations (conhost не decode).
4. Для unchanged viewport проверить delta ExecuteCount=0 и сохранение ready frame refs; для terminal отказа repeated geometry/scroll не увеличивают failed-page executions. Force refresh/new base identity дают ограниченный new admission. При deadline сохранить phase, последние counters/worker identities и owned cleanup receipt; не повторять длинную серию без причинного изменения.
5. Отдельный узкий synthetic editor negative command уже подготовлен: `Invoke-ActualSurfaces.ps1 -Backend Managed|Native -EditorRetryOnly -OutputDirectory <own evidence>`. Он проверяет actual editor pipeline, но не запускает MainWindow48-page reproducer и не подменяет его acceptance. Internal240s/outer300s конечны; не использовать как soak.

Original dispatcher cause UNKNOWN_CAUSE / foreground ENVIRONMENT_BLOCKED / real incidents REAL_NOT_VERIFIED не переводятся в PASS. Отчёт53 не исправляет задним числом прежние failed receipts. Corpus73 и Full не повторять без codec/source cause.
