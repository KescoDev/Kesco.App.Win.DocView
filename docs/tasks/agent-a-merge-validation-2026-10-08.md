# MERGE-VAL-04 — агент А, проверка изменений merge

**ACTIVE по поручению пользователя 08.10.2026 12:38 МСК. Исполнитель А; Б WAIT.**
Каноническое задание находится в `codex/docview-rewrite`. Оно заменяет прежнее назначение post-merge validation Б и прежний WAIT А. Новые development-ветки создаёт координатор после законченного отчёта А и его review; сейчас их не создавать.

## Точная проверяемая версия и рабочее место

- Product merge: `614c81105544afcc5e0be3f496d1f9fed5e5cac0`.
- Product tree: `8424a63bb255b9d0f075b7df1c7ddfff763a9b6f`.
- Предыдущая integration: `a1f6aff89639ec494cfcc2d35588c0d8c33f0540`.
- Parents агентов: А `b6d8170b303201700403decdc0f3891e24fb9b8c`, Б `e54544b4e2d8086a968b3417a442cc3b1cdcf96e`.
- [Manifest](../audits/merge-2026-10-08/manifest.json) содержит точный список 226 changed paths относительно предыдущей integration. Последующий coordinator commit меняет только задания/отчёты; его SHA не подставлять вместо проверяемого product source.
- [Review](../audits/merge-2026-10-08/coordinator-review.md), [новое состояние стенда](local-master-stand-baseline-2026-10-08.md).

Сохранить существующие checkout, local/untracked/experiments и пользовательский DocumentEditingHostService.cs. Не reset/clean/force/rebase. Выполнить fetch integration и своей текущей ветки; использовать отдельный **detached worktree на exact product merge**, например:
```powershell
git status --short
git fetch origin codex/docview-rewrite codex/agent-a-b15-b18
git worktree add --detach ..\docview-merge-val-04 614c81105544afcc5e0be3f496d1f9fed5e5cac0
git -C ..\docview-merge-val-04 rev-parse HEAD
git -C ..\docview-merge-val-04 rev-parse 'HEAD^{tree}'
```
Если каталог уже существует — проверить происхождение или выбрать новый; не затирать его. Это не создание новой ветки. Задание прочитать из свежей integration, поскольку сам product merge ещё содержит исторические назначения; **это задание приоритетно**.

Строить в этом worktree, не использовать оставшиеся binaries другой ветки. Зафиксировать source/tree, SDK/configuration, hashes WPF/Application/Infrastructure/Imaging.Worker и фактически запущенных proof tools. Сохранять первый failure. Никаких builds/tests параллельно с GUI и никаких фоновых SQL/archive mutations Б.

## Область проверки

Составить короткий test→changed contract/path mapping. Только changes merge и прямые стыки. Не полный unfiltered suite/FullTests, не весь performance audit и не историческая 31-form GUI matrix. Ранее принятые результаты использовать как исходные evidence, не суммировать перекрывающиеся counts и не выдавать их за запуск merged SHA.

1. **Build/composition.** Release build изменённых solution projects и WPF entry point с реальными helper deployments. Собрать только нужные proof projects. Проверить ссылки/доступность фактических menu factories B13–B18, controlled demo/native boundaries, правильное parent/child lifetime. Guard core blobs сравнить с manifest; отдельный полный Guard suite не нужен, core не менялся.
2. **Recovery actual desktop (обязательное).** Запустить `tools/validation/pre-merge/Test-DesktopRecoveryWiring.ps1` после сборки DesktopRecoveryProof и Supervisor. Реальный DemoIncomingDesktop/factory/window, stable authority до lazy init; Unknown→proven NotStarted/CleanupFailed→clean NotStarted; повторный отказ cleanup; explicit NewImport создаёт новый intent; старый не повторяет prepare/submit/audit. Повторный процесс читает исходные durable journals. Проверять фактические кнопки и terminal proof, а не только result Success. В fixture approved requisites/technical faults контролируемые, не production acceptance.
3. **Main entry/restart и B13.** `tools/validation/b13-b14/Test-DocViewIncomingRestart.ps1`: реальное меню/окно реквизитов, один canonical image после lost reply и смены имени original, recovery без replay, hash originals, actual exit. Дополнительно targeted existing regression для ordered held imports, malformed second input, source handle rename/replacement, CAS failure, cleanup debt; выбрать изменённые классы/cases, не все tests проекта. Один связный save→open→subset/remainder/explicit recovery и captured image-delete сценарий в private simulator, если не покрыт выбранным existing proof. Native SQL путь пока не подключён — не трактовать fixture image IDs как SQL IDs.
4. **Viewport и PDF preparation.** Один запуск fixed proof `tools/validation/pre-merge/Test-PreMergeCorrections.ps1` с exact A private synthetic corpus и свежим ArtifactDirectory. Проверить TIFF/PDF A→cancel B→A/rapid navigation по final page/revision/pixels, independent window close; default cache OFF (встроенная ON-regression допустима, default не менять). Mega PDF 877338012 bytes / SHA256 `175B989B08DE6BB6B02EED95838F0ABC5FEA46FB052777F288C1E3A2C9A3A8B2`: все 8 strict geometry pages, прежний decoder 512 MiB, malformed/cancel/owned cleanup. Не запускать -Baseline/-OriginalWorker и старый сравнительный benchmark; он уже диагностирован. Если corpus недоступен, записать конкретный BLOCKED, не генерировать похожий файл под старым hash.
5. **B14 и B15–B18 стыки.** Целевые tests/короткие существующие GUI proofs затронутых contracts: actual TIFF/PDF mark/read-back, independent Download/Email/Print rights/audit, no replay при Unknown, local collision/partial receipt/locked cleanup; finished stream/lease ownership в mail/print, captured UDC target/form/duplicate callback, incoming/fax save→B13, distinct document/form confirmation. Достаточен один связный доступный сценарий каждого изменённого стыка и связанные negative cases. Simulator EWS/print/fax не выдавать за настоящую отправку/печать/звонок; никаких внешних получателей/номеров. Parent close должен дождаться окон/worker drain.
6. **SQL-стенд — новая baseline.** Выполнить точечную проверку из [отдельной записки](local-master-stand-baseline-2026-10-08.md), без полного schema/column audit. Проверить фактическое наличие шести master procedures, extended procedure, зарегистрированных local WSC, установленной DLL/hash, текущих server options и IPv4 fix. Сверить локальные install/smoke receipts. Отчёт А уже содержит SQL→WMI move/copy/UDP smoke; не переустанавливать пакет и не выполнять Repair-GetIP для повторного доказательства. При необходимости повторить только finite private-file smoke с доступными правами, сохранив исходный failed receipt; не менять grants/options/DDL и не выполнять destructive business delete/merge. Важно: 14-byte fixture доказывает перенос файла, **не** валидность TIFF/реальное UI archive save. Проверка только sysadmin не доказывает права обычного оператора. Неподключённый native save в merged product — известная задача завершения B13, не новый regression merge. Фактическое исчезновение заявленной зависимости или несовпадение установки отразить отдельно.

## Владение, ограничения и выполнение

А временно получает право выполнять перечисленные validation tools и стендовые read-only/private-fixture проверки; product/Guard/SQL definitions read-only. При дефекте — завершить независимые проверки и описать точный воспроизводимый failure, не превращать validation в разработку B13–B18. Только необходимый harness fix допускается в `tools/validation/merge-2026-10-08/`; зафиксировать его отдельный SHA и source/binary mapping, не подменять merged product. Никаких чужих процессов, нового server workflow/таблиц/полей, автоматической смены опций, production writes или установки зависимостей.

Guard438ee53: Local/session lease, finite independent supervisor, actual whole owned process tree exit, drained pipes, normal code/forced cleanup отдельно, lease release. Общие SQL/archive fixtures строго последовательно даже между сессиями. Full-page cache OFF; schema/column checks OFF. Для SQL2008R2 делать только оценку совместимости изменённых production SQL по исходникам; SQL2022 runtime не объявлять SQL2008R2 acceptance. SQL2022-only installation tools не являются production adapter SQL.

## Отчёт и публикация

`docs/audits/merge-validation-2026-10-08/agent-a-merged-validation.md` и `.json`:
- task MERGE-VAL-04, exact tested source/tree, binary/proof hashes, команды и test→path mapping;
- PASS/FAIL/BLOCKED/OUT_OF_SCOPE для каждого пункта; first failure и состояние после него, без retry-until-green;
- result SUCCESS_SCOPED / FAILED / BLOCKED и status COMPLETE, когда все выбранные проверки исполнены либо имеют конкретную подтверждённую внешнюю блокировку;
- фактический desktop evidence, native outputs/original integrity, exit/cleanup/lease;
- отдельные DB dependencies installed/observed, operator identity class (без секретов), smoke scope и оставшиеся native product/permissions/DNS/delete gates;
- понятный список оставшихся B13–B18 задач и владельцев; непроверенные external production gates не выдавать за PASS.

Raw images/TRX/большие bundles/реальные документы оставить вне Git; безопасные summaries и hashes — в отчёте. Результаты перенести **только в свою существующую** `codex/agent-a-b15-b18` (обычный fetch/merge coordinator docs при необходимости), без merge product ради публикации отчёта. Stage только два reports и необходимый новый harness; обычный push `HEAD:refs/heads/codex/agent-a-b15-b18`. Integration/main/ветка Б — не писать. После handoff ждать координатора, новые ветки самостоятельно не создавать.

Завершённый отчёт не обязан скрывать FAILED/BLOCKED. После его review координатор создаст новые ветки от зафиксированного integration base, включив обнаруженные ошибки в задания соответствующих владельцев. Незавершённый прогон не считается выполнением условия перехода.
