# A-DEV-02 — проверка existing rendition desktop

Задание: [контракт до реализации](agent-a-existing-rendition-desktop-assignment.md),
[задание координатора](../tasks/agent-a-existing-rendition-desktop.md).
Ветка `codex/agent-a-development`; база координатора
`d1ad40799a12cb537c79eb1853199a33c249f3cc`.
Первичная реализация `246ffdec6131369fec010aafe6b2c6dc173b2d7b`;
финальный implementation/tool/test SHA и tested SHA
`940fe52f86d5b46705ae0e27c63beba326122d34`.
Последующие изменения относятся только к документации.

## Что подключено

Существующий standalone root `--demo-save` / `--demo-save-unc` сохраняет
новое изображение и печатную форму в документ фактического завершённого receipt.
Это выбранный документ последнего complete результата, а не произвольный ID
или новый общий catalog browser. Перед review повторно проверяются точная
операция и полные текущие facts. Источник — существующий opaque local import.
Печатная форма ограничена разрешённой fixture Type 1 / Form 7.

Первая печатная форма и повторная замена различаются. Повторная замена явно
показывает все matching IDs и последствия MakeMain, требует согласия, затем
отдельно разрешает судьбу affected dirty editor. Cancel не означает discard.
Admission после review, existing bounded reservation, coordinator/catalog/journal
используются повторно. Actual receipt захватывается до cleanup; unknown или
pending subset remainder блокирует другие writes внутри portable command gate.
Отмена следующего source picker не теряет последний complete target.

Complete обновляет readonly список actual committed content. Metadata удаления
старой формы не удаляет её canonical file или историю. Recovery и same-process
reopen используют originating OperationId; явное завершение дописывает только
недостающие группы без повторной публикации изображения. Source editor не
checkpoint/reset автоматически. Новых SQL targets, RPC или DataAccess изменений нет.

## Тесты и команды

Все новые тесты написаны после реализации логики и компоновки. Новый класс
`DocumentRenditionDesktopTests` содержит 27 исполняемых случаев:
17 portable admission/review/lifetime, четыре actual-worker workflow,
четыре signature-kind случая, all-matching proof и late-complete notification
regression. Actual-worker тест с MakeMain содержит шесть комбинаций, но считается
одним тестом, а не шестью дополнительными случаями.

Actual worker проверяет обе ветви MakeMain для main/secondary и sole printed
replacement, stale destination, отозванные права, неправильный form/type,
occupied dirty registration, actual registered fax history, потерю ответа,
reopen/read-only recovery/explicit completion и hashes исходника/старых файлов.
В sole fixture обычное изображение убирается существующим ImageDeletion API;
desktop не получает нового delete command. All-matching proof проверяет удаление
обоих старых matching IDs и сохранение unrelated image. Signature/DSP kinds
1/2/100/101 проверяются на втором matching image, а не только первом.

Последовательные предварительные прогоны: `rendition-focused-1` 84/84 (22.41 s),
`rendition-runtime-first-2` 25/25 (228.49 s),
`rendition-notification-regression-1` 2/2 (27.87 s), normal native exit 0.
Эти результаты дополняют, но не заменяют финальный unfiltered прогон.

```powershell
dotnet format 'Архив документов.sln' --no-restore --include <changed-CSharp-paths> --verbosity quiet
dotnet format 'Архив документов.sln' --no-restore --include <changed-CSharp-paths> --verify-no-changes --verbosity quiet
dotnet build 'Архив документов.sln' -c Release --no-restore -v:q
tools/validation/rendition-desktop/Invoke-RenditionDesktopMatrix.ps1 -ArtifactDirectory $freshPrivateMatrix
tools/validation/combined/Invoke-CombinedTests.ps1 -ArtifactDirectory $privateEvidence -RunName rendition-full-final-1
```

Focused format/verify прошли. Post-commit Release build exact tested SHA:
0 warnings/errors, 10.91 s. Общие supervisors, deadlines и assertions не ослаблены.
Full `rendition-full-final-1`: **2135/2135 PASS**, 0 failures/skips/not-executed,
normal actual native exit 0, **776.16 s**, один unfiltered финальный прогон.
Оба documented SQL/save opt-ins включены; без filter/fixture preparation/schema
или column checks. Supervisor SourceSha соответствует tested SHA выше.
Все 27 новых rendition cases прошли в этом полном прогоне.

Discovery с теми же binaries/source и обоими opt-ins: normal exit 0, **3.51 s**,
**2109 definitions = 2109 distinct TRX test IDs**. Три существующих deferred
MemberData группы DocumentReleasePersistenceTests дают 10/7/12 результатов
(+9/+6/+11), то есть 26 дополнительных cases: **2109 + 26 = 2135**.
Baseline 2108 + 27 новых = 2135; zero unexplained exclusions/skips.
Private discovery output/supervisor/reconciliation сохранены рядом с TRX.

## GUI и визуальная проверка

`gui-matrix-final-1/matrix.json`: **14/14 PASS**, одна полная serial матрица.
Семь случаев на local и семь на marked UNC: Full, CancelPicker, CancelForm,
CancelReplacement, DirtyCancel, Unknown, CloseReview. Каждый child имеет
actual normal root exit 0 и observed worker completion, неизменность исходника
и прежних canonical files, точный publication count. Forced cleanup не считается
успехом. Full даёт четыре операции, три текущих изображения, одну form 7,
одну replacement-history запись и legacy main fallback к исходному изображению.
Readonly текущий список обновляется до трёх строк.

Unknown сохраняет две опубликованные операции: seed и rendition. Все следующие
writes отказывают, same-process reopen сохраняет exact IDs, readonly probe
показывает missing required groups; fresh explicit completion не публикует файл
повторно. После завершения следующий review доступен и отменяется без записи.
DirtyCancel сохраняет прежний dirty editor и enabled Undo после явной отмены.
CloseReview завершает root во время принадлежащего ему confirmation.

Независимый supervisor: 600 s scenario / 65 s step; UIA действия ограничены
8 s, ожидания состояний конечны. Ввод только своему PID/HWND в Nick session 10.
Неожиданное открытое меню/диалог не может продлить сценарий бесконечно.

Layout — expanded AddDB: слева Документ/Лица, справа Описание/Изображение/Связи,
внизу Main, статус, OK/Отмена. C# WPF, без XAML, новых assets или legacy resource
механизмов. Actual inspected PNG: preliminary local `02-add-rendition-ready.png`
и `07-exact-all-matching-confirmation.png`; final UNC repeated review/confirmation/
readonly recovery и local preserved dirty editor перечислены в handoff. Legacy baseline SHA/path указан
в assignment. Matched legacy executable отсутствует: **SOURCE_REFERENCE_ONLY**,
не pixel/DPI/runtime visual acceptance. Новые формы остаются у А.

## Первые ошибки, evidence и ограничения

Первый build при расширении worker tests дал три ошибки: Span переживал await
в двух assertions, ошибочное имя RefreshCommand. Исправлены precomputed hash
arrays и существующий ReviewCommand. После того failed build был ошибочно
запущен `rendition-runtime-first-1` со старыми binaries (17/17, 20.51 s).
Этот прогон сохранён и явно **исключён из runtime acceptance**; причина записана
в `rendition-runtime-first-1-invalid.json`. Nullable warning последующей сборки
исправлен до tested SHA. Ни одного теста или GUI case не удалено ради PASS.

Private evidence: `%TEMP%/docview-rendition-desktop-876a3d7d624443559872d1fd5ce8cb1d`.
Manifest `tested-candidate-manifest.json` фиксирует exact SHA и hashes WPF DLL,
deployed worker DLL, tests DLL и обоих GUI scripts. Raw JSON/TRX/PNG/logs,
synthetic metadata и binaries не входят в Git. Source hashes не выводятся в лог.
Все пять fingerprints повторно совпали после full suite. Независимая проверка
14 GUI PID/start-time owners и `final-stand-release.json` на **2026-10-06
17:48:11 UTC**: ноль DocView/worker/testhost и чужих test-runs; desktop и SQL/save
fixture освобождены. Никаких foreign processes или cleanup с forced PASS.

Несколько legacy matching images проверены pure full-group guards/proof и
existing boundary source contract. Public stand workflow всегда заменяет все
matching images и не создаёт старые дубликаты; отдельная actual-worker fixture
с несколькими прежними canonical printed images не изготовлена. Не заявляем её
проверенной. Все шесть Main/sole комбинаций, fax-history, права/stale/occupied и
response-loss выполнены с actual worker. GUI непосредственно покрывает dirty
Cancel; injected failures/busy/signatures дополнительно покрыты contract tests.

Editing capture, ordinary ReplaceImage/CopyImage, general target browser, native
Save-to-original/full RPC, master merge/delete, native follow-ups, B14/browser,
new-process recovery без trusted handle, SQL2008R2 runtime и production parity
не активированы. Existing DIV-131/C1 DIV-137 сохранены, новых DB write patterns нет.
BUI-F06 и catalog-worker cold-read flakiness остаются OPEN; успешный текущий
прогон не устанавливает причину предыдущих intermittent failures.
B13.01/B13.02 остаются InProgress.
