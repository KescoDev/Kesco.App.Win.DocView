# A-DEV-02 — existing rendition / printed replacement handoff

Ветка исполнителя: `codex/agent-a-development`. Координаторская база
`d1ad40799a12cb537c79eb1853199a33c249f3cc`,
[задание](../tasks/agent-a-existing-rendition-desktop.md).
C1 принят отдельным [review](agent-a-recovery-retention-review-2026-10-06.md).
Данный handoff — executor submission, не coordinator acceptance.

## Exact source и границы

Initial implementation `246ffdec6131369fec010aafe6b2c6dc173b2d7b`.
Final implementation/tool/test source и tested SHA
**`940fe52f86d5b46705ae0e27c63beba326122d34`**.
Report SHA после docs-only commit фиксируется в отдельном
`agent-a-existing-rendition-desktop-publication.md`; самоописывающий Git hash
не подставляется вымышленным значением. Runtime/tests/tools после tested SHA
не меняются. Raw binary/tool hashes закреплены private manifest.

Новый local-import desktop добавляет изображение или printed form 7 в документ
actual complete receipt на local и marked UNC. UI показывает readonly captured
facts и Main, различает first insert / replacement всех matching images,
требует explicit replacement review и отдельный draft disposition для affected
shared editor. Native authority не выводится из stand ID. Existing engine,
journal, provider, registry/reservation остаются единственными владельцами.

Captured source и target пересматриваются до эффектов/после warning/review;
double-submit не даёт второго dispatch. Unknown/remainder C1 hold работает
в обоих направлениях между старым save/subset и новыми rendition commands.
Actual result захватывается до cleanup, exact handle переживает cancelled
review/close/error и same-process reopen. Readonly recovery и fresh explicit
completion не публикуют file повторно. Complete refresh показывает current
committed content, не автоматически checkpoint/reset исходный editor.
Старые receipts/history/canonical files сохраняются.

Ordinary full-image replacement/CopyImage/editing capture, general target
browser, deletion/merge desktop, native full/master RPC/follow-ups, B14/browser
и SQL2008R2 runtime остаются закрытыми или незавершёнными. B13.01/B13.02
**InProgress**, production parity не заявляется. Все 40 frozen B paths,
четыре MainWindow, shared styles/CommandIcons, Persistence/DataAccess неизменны.
Семь прежних output roots Б также не затронуты. Код Б не импортировался.

## Проверка и первые ошибки

[Подробная validation](../features/agent-a-existing-rendition-desktop-validation.md)
содержит команды, unique-case counts, сведения о первых ошибках и scopes.
Focused format/verify и exact-source Release build: 0 warnings/errors, 10.91 s.
27 новых случаев: capture/admission/retention/ownership/cleanup, actual worker
MakeMain/sole, stale/rights/type/dirty owner/fax history, readonly lost-response
recovery/completion и complete-result preservation после failing UI notification.
Предварительные pass runs: 84/84, 25/25, 2/2; не складываются в unique full count.

Один final unfiltered SQL/save opt-in `rendition-full-final-1`: **2135/2135 PASS**,
zero failures/skips/not-executed, normal actual native exit 0, **776.16 s**.
Supervisor/TRX pin exact tested SHA. Все 27 новых cases прошли также в full run.
Последующая discovery с обоими opt-ins: exit 0, **3.51 s**, **2109 definitions**
совпадают с **2109 distinct TRX IDs**; существующие deferred MemberData группы
10/7/12 дают дополнительные 26 cases, **2109+26=2135**. Baseline 2108+27=2135.
Ни одного unexplained exclusion. Команды в validation, raw receipts private.

Final GUI **14/14**, одна serial `gui-matrix-final-1`, все actual normal exit 0.
Local + UNC: Full, CancelPicker, CancelForm, CancelReplacement, DirtyCancel,
Unknown, CloseReview. Публикации/counts/Main/history и source/old canonical
hashes проверены после фактического закрытия. Проверены все 14 PID/start-time
owners независимо от `Success`: ни одного прежнего владельца не осталось.
Unknown: seed+rendition две операции; reopen, readonly missing-groups probe,
explicit completion без нового image; next review открыт/отменён без записи.
DirtyCancel: старый dirty editor и Undo остаются; Cancel не делает discard.

Первый build новых worker tests: три compiler errors (Span across await и
неверный RefreshCommand). Исправлены без ослабления production predicates.
Ошибочный `rendition-runtime-first-1` после failed build использовал старые
binaries: сохранён и **исключён из acceptance**, annotation JSON рядом.
Nullable warning исправлен до tested source. Deadline/memory/supervisor
не увеличивались; tests/GUI cases не исключались ради PASS.

Multiple matching legacy duplicates: pure full-group guards/proof и existing
boundary source contract, не actual-worker legacy duplicate catalog fixture.
Это ограничение не скрывается суммированием worker/GUI results. Runtime stand
проверяет обе Main ветви и sole/main/secondary, actual fax history и stale/rights/
type/occupied draft. Signature/DSP 1/2/100/101 проверены pure rules на втором
matching image; busy/injected cleanup failure дополнительно portable tests.

## Визуал и ownership передачи

Expanded AddDB layout реализован programmatic C# WPF: слева Document/Persons,
справа Description/Image/Links, Main и OK/Cancel снизу. Нет XAML, новых assets,
legacy ResourceManager или общего style redesign. Confirmation короткий,
с точными IDs/count и последствиями; это assignment-required safety review,
не выдуманное старое окно. Основные views не содержат SQL/file/image business code.

[Candidate forms](../ui-handoff/agent-a-ready-forms.md) перечисляет exact paths,
states, UIA IDs и resources. Новые формы и изменённый standalone root остаются
у А до отдельной передачи; whitelist Б не расширен. Actual final PNG inspected:
UNC `06-repeated-printed-ready.png`, `07-exact-all-matching-confirmation.png`,
`04-rendition-readonly-recovery.png`; local DirtyCancel
`08-preserved-dirty-printed-editor.png`. Предварительные local review и
confirmation также inspected. Legacy exact SHA/gitlinks/path в assignment.
Matched legacy executable отсутствует: **SOURCE_REFERENCE_ONLY**.

## Private evidence и освобождение стенда

`%TEMP%/docview-rendition-desktop-876a3d7d624443559872d1fd5ce8cb1d`:
`tested-candidate-manifest.json`, TRX/supervisor receipts, discovery reconciliation,
`gui-matrix-final-1` receipts/PNG, `gui-independent-owner-check.json`.
Raw logs/document facts/screenshots/binaries не попадают в Git.

Перед запуском использован published B handoff `8bd0c3c` и fresh process check:
foreign GUI/testhost/test-run отсутствовали, Nick session10 доступен. GUI,
actual-worker focused runs и full SQL/save suite выполняются последовательно.
Чужие окна/PID/данные не трогались, код Б не импортировался. Reused marked UNC
`\\localhost\DocViewMigration_SaveSim` и synthetic source; без новых SMB/ACL,
SQL schema/columns/import/reseed или production config changes.
Final stand release **2026-10-06 17:48:11 UTC**: zero DocView/worker/testhost,
zero foreign test-runs; desktop и SQL/save fixture **released**. Все 14 GUI
PID/start-time owners independently gone; все пять binary/tool fingerprints
совпали после полного suite. `final-stand-release.json` и discovery reconciliation
сохраняют exact source/normal exits. Нет persistent reservation или foreign cleanup.

BUI-F06 и прежняя catalog-worker cold-read flakiness остаются **OPEN**;
зелёные текущие результаты не устанавливают причину historical intermittent
failures. После ordinary own-branch push ждать coordinator review; own branch
опрашивать раз в пять минут **только после push**, не во время выполнения задачи.
Coordinator START-HERE/state/review не изменены.
