# Agent A — MERGE-VAL-02, 07.10.2026

**Итог FAILED; обязательные UNC и combined GUI BLOCKED.** Полный unfiltered automated suite прошёл 2220/2220. Demo не завершил обычное закрытие дочернего окна. DemoChildConsistency после исправления validation API прошёл. SUCCESS/coordinator acceptance не заявлены; Б остаётся WAITING_FOR_POST_MERGE_VALIDATION, новые ветки/этапы не открываются.

Проверен опубликованный продукт `00a1dec5a33d4965c636c0ff0abdc625ad71341b`, tree `71faf53856ca97d00ede6f1b06d2196e5828a011`, по [заданию координатора](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/71cfa0870a0786461049a4d860b958309cf904f2/docs/tasks/post-merge-validation-2026-10-07.md). A-ветка доставляет инструменты/отчёт и не подменяет tested SHA. Команды, сроки, counts, hashes, exit/lease proof и точные TEMP locators: [agent-a-receipt.json](agent-a-receipt.json). История supervisor: [stand-filter-findings.md](stand-filter-findings.md).

## Build и полный suite

Detached checkout `C:/docView_migration/docview-mval02-f98c1809` был чист перед fresh Release build. Windows 10.0.26200.0, SDK 10.0.401.

```powershell
dotnet build "Архив документов.sln" -c Release -m:1 -v:q --disable-build-servers /p:UseSharedCompilation=false
```

Обычное фактическое завершение exit0, 0 warnings/0 errors, 76.64 s, deadline900 s. Debug UIAutomation — byte-identical копия fresh Release. Пять native AFTER product fingerprints повторно совпали с текущими fresh Release binaries.

Существующий Invoke-CombinedTests выполнен без Filter через внешний finite lease/owned-process harness версии `b16a4b40e5b963ff03922b7b7b45b7b7da09bb01`. SQL/save stand opt-ins включены штатным runner для child:

```powershell
& tools/validation/post-merge/Invoke-PostMergeStandCase.ps1 -Repository C:/docView_migration/docview-mval02-f98c1809 -ArtifactDirectory <fresh TEMP> -Case FullTests
# Внутри, из exact checkout:
& tools/validation/combined/Invoke-CombinedTests.ps1 -ArtifactDirectory <case directory> -RunName mval02-full -DeadlineSeconds 1860
```

Discovery/TRX: 2194 definitions, различий по именам0; 2220 cases/уникальных execution IDs, 26 дополнительных data-driven executions. Ссылки на definitions присутствуют. Passed2220, failed0, notExecuted0, все UnitTestResult.outcome=Passed, skips0. Suite700.94 s, normal native exit0, forced cleanup=false. Outer deadline1980 s, runner1860 s, test-session1800 s, native hang300 s. Все652 retained own instances отсутствуют; StandReleaseSuccess=true.

Исполнены SqlStand229 results, DocumentSaveStandRuntime9 definitions, EditingNativeWorker39, ProcessRenderer9, DocumentOutput146 results. Это synthetic opt-in execution proof, не production SQL2008R2 acceptance. Успешный полный run после дальнейших tool-only изменений не повторялся.

## GUI на exact binaries

| Gate | Итог | Наблюдение |
| --- | --- | --- |
| SearchWorkflow | PASS | 3 checks: выбор/просмотр/возврат, cancel/reopen, nested picker shutdown |
| SearchOwnerCorrections | PASS | 3 checks; membership/DocumentWork/final B FolderName и owner close |
| Workspace Demo | FAILED | main page3, child1→2; actual child closure не завершилось за25 s |
| Workspace Sql | PASS | navigation/audit cards/owner shutdown; read-only metadata unchanged |
| Workspace SqlChild | PASS | native signatures, minimum layout/scroll/reload, independent pages, normal child close |
| DemoChildConsistency | PASS после tool correction | native combo/selection/footer/paint до/после capture, normal child/root close |
| Image Full local | PASS | существующие edit/save/replacement/delete assertions и canonical/history preservation |
| Image Full approved UNC | BLOCKED | unreadable descendant, Win32 AccessDenied5; scenario не завершён |
| Image LostSave local | PASS | exact-save reconciliation после lost response |
| Image LostDelete local | PASS | exact-delete reconciliation после lost response |
| Final B native AFTER | PASS в ограниченном scope | 12 synthetic native phases,96 DPI;9 tooltips,12 focus-after-Tab/row reachability |
| Native last-line supplement | PASS | 2 native read-only summary/prompt checks после programmatic scroll |
| Combined scoped7 | BLOCKED | только ui-self-test завершён; остальные6 gates не завершены |

Все проверки последовательны. Deadlines: search420 s/step60 s, workspace600/65, image outer720 и штатный worker600/65, native AFTER720/90, last-line180/60, combined outer3000 s с неизменными case deadlines. Existing action/wait deadlines не ослаблены.

Оригинальный workspace matrix Demo,Sql,SqlChild,DemoChildConsistency остановился на Demo. Sql/SqlChild затем выполнены независимо; Demo не повторялся до случайного PASS. Consistency запущена отдельно из ignored snapshot. Combined selected ровно7: ui-self-test,shell,archive-sql,archive-sql-notifications,NativeContent,EditorConflict,SaveRecovery, а не историческая matrix53.

Каждый PASS имеет normal exit и собственный exit/lease proof. В FAILED/BLOCKED известные retained instances завершены при cleanup, но failed-run StandReleaseSuccess=false. Непрочитанный AccessDenied потомок не доказан отсутствующим этим retained subset.

Осмотрены12 native AFTER основных checkpoints и4 popup checkpoints, Demo first-failure-43, consistency first-failure-19 и child-page2-consistent-19, exact-save-recovery-66, exact-delete-recovery-109, summary-last-line. Native AFTER — synthetic host, не normal application; MatchedLegacyRuntime=false. Literal expected Tab-order не заявлен: aggregate NativeTabOrder пуст, наблюдался focus после Tab в12 phases. Нет matched legacy/high-DPI/keyboard-scroll claim.

## Findings

**MV02-A-01: Demo child close FAILED.** Existing Demo: main page3 → открыть child → child page2 → close → wait actual child closure. Через25 s child открыт, toolbar отключена, frame очищен, footer page2/3. Worker/supervisor exit1; cleanup own exits доказан, lease=false. SqlChild и исправленный consistency при иных sequences закрываются; этот результат не отменяет first failure Demo.

Точки отдельного расследования на новом назначенном target: [DocumentWindow.OnClosing](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/00a1dec5a33d4965c636c0ff0abdc625ad71341b/src/DocView.Presentation.Wpf/DocumentWindow/DocumentWindow.cs#L116), [DocumentContentSurface.CloseAsync/DisposeAsync](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/00a1dec5a33d4965c636c0ff0abdc625ad71341b/src/DocView.Presentation.Wpf/Content/DocumentContentSurface.cs#L272), [ThumbnailLane disposal/drain](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/00a1dec5a33d4965c636c0ff0abdc625ad71341b/src/DocView.Presentation.Wpf/Content/ThumbnailLane.cs#L161), [DocumentWindowViewModel disposal](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/00a1dec5a33d4965c636c0ff0abdc625ad71341b/src/DocView.Presentation.Core/Archive/DocumentWindowViewModel.cs#L96). Root cause не установлен. Минимальное предложение: типизированно наблюдать каждый awaited shutdown stage, проверить ownership/cancel-before-drain после смены child page и менять только подтверждённый путь с targeted regression. Timeout relaxation не исправление. Product patch и новый integration SHA назначает координатор.

**MV02-A-02: validation getter исправлен; consistency PASS.** Первый snapshot получил SelectionPattern, затем вызвал отсутствующий GetCurrentSelection(). Local framework reflection подтверждает Current.GetSelection(). Initializer исправляет только getter в копии, сохраняя selected-element/count и все combo/footer/render assertions. Visible thumbnails не были причиной. Первый failed receipt сохранён; provider/accessibility defect не заявлен.

Fresh targeted run `%TEMP%/docview-mval02-child-selection-api-6f664639fd704ebeaeeb0d9c046f7649`: child1→2, combo2, SelectedThumbnail=Preview.Thumbnail.2, footer2/3 и painted marker2 согласованы до/после одного capture, historical/current footer glyph hashes совпали. Normal exit0, own exits/StandReleaseSuccess=true, child/root ordinary close завершены. Screenshot осмотрен. Scope — externally observed synthetic page publication, не production decoder revision.

**MV02-A-03: UNC/combined BLOCKED.** Первый UNC был прерван на adapted null StartTime. Typed kernel reader исправляет adaptation/module-enumeration путь, но повтор UNC и первый combined получили Win32Exception NativeErrorCode5, NativeGetter=KernelIdentity, ActualExited=null. Final kernel-reader ProcessChurn прошёл74 retained instances; это не устраняет GUI AccessDenied. Unchanged refusal далее не повторялся. ACL/права/OS не менялись, чужие процессы не завершались.

Нужен отдельный scope установить документированный контракт доступа к этому потомку и доказуемое ownership/конечное завершение, сохраняя fail-closed. Пока unreadable state остаётся, gates BLOCKED. Cleanup subset и поздняя fresh inventory не подменяют полного failed-tree proof.

## Tooling и stand

После original frozen-tool задания пользователь явно разрешил guard/tool corrections и GUI. Product src/tests/projects не изменялись. Exact checkout теперь не полностью чист: только8 tracked validation guard/wrapper overlays, hashes в receipt. Не заявлена unmodified automation tree.

A SQL-free GUI используют Local mutex; SQL/full сохраняют Global, combined дополнительно Local. Foreign-session native metadata сохраняется для ownership graph; relevant unreadable state блокирует. A guard/wrapper fixes доставляются в A; B изменения — отдельный [patch](../../../tools/validation/post-merge/CompletedDialogStandGuard-session.patch), без импорта B implementation. [Tools README](../../../tools/validation/post-merge/README.md).

A existing guards17/17, B15/15, session/multi-identity20/20 PASS. Исправлена Windows PowerShell JSON array normalization; second surviving child вызывает отказ. First failures сохранены. Unchanged diagnostic churn PASS не выдан за исправление native failure; первый native code отсутствует и не угадывается.

[Child initializer](../../../tools/validation/post-merge/Initialize-ChildConsistencySnapshot.ps1) извлекает pinned binary fixture из `c0f174b58d58478f39f3949fb409777784b650d4`; PNG SHA256 `8dd4d380cf6341989987579ca2d6e48557632c27e1555464fc62ecfe34d51603`. Snapshot адаптирует2 paths и1 неверный getter, сохраняя assertions/deadlines/UTF8 BOM. First snapshot hash `d5ad03ad469b8b9dc9998c363cb015fc0e8dae1ce9bdab6ee85ec05b5520bda1`, corrected `853a124afaefa65ac2ff64c19c8dd92e4fb78412df9108f41f2f0a0e2915dfac`. Tracked PNG нет. Last-line supplement target явно заменён на exact00a1dec.

Full pre/post и отдельный final read-only Global lease check подтверждают Developer synthetic stand:140 marker rows, synthetic Windows operator marker, отсутствие distribution registrations. Original archive PDF SHA256 неизменен: `F5F8C352C9099FF6E08D53E4BCF870271C054298B2FC02DDA8135069A536490B`. Final fresh inventory/acquire/release успешны, read-only check child не создавал; failed receipts не изменены. Позже consistency повторила SQL-free GUI, её exit/lease доказаны отдельно.

Setup/reseed/schema/column checks/production/DDL отсутствуют. Successful image assertions сохраняют canonical/history по B13 fixture contract. Partial failed UNC synthetic scopes/files могут остаться; whole rollback не заявлен, неизвестные staging/history не удалялись. Full-size cache остаётся off по умолчанию. Raw TRX/PNG/SQL/error records только TEMP; Git содержит sanitized text/receipt/tools/hashes, без private content.

Инвентаризация прочих wrappers: ui-parity WorkspaceVisuals/ViewerEdges/ShellLayouts/RuleEditorStates/MetadataVisuals/DialogAdaptationLayout/AssignedLayouts/CompletedDialogs — historical/BEFORE matrices, повтор вне scope. MainWorkspace/WorkspacePropertiesReadOnly и subset/rendition desktop перекрываются назначенным workspace/navigation/image scope; нового риска для полного повторения не установлено. SearchNeighborReadiness/Invoke-SearchWorkflowTests — соседний historical coverage. Combined прочие catalog/type/source/folder/messages/work/stamps/preview/save/fax/recovery variants/web-selection не назначены scoped7; их отсутствие не выдано за PASS. Guard и PageConsistencyEvidence automation contracts проверены адресно.

F06, real catalog-worker cold-read, production/legacy/high-DPI/native transport/B14/browser остаются отдельными gates. Нет нового save/delete/DB workflow, внешних отправок или browser activation.

Доставка только обычным push `HEAD:refs/heads/codex/agent-a-development`. Integration/B/main/tags/submodules не публикуются. Пользовательский untracked DocumentEditingHostService.cs и другие worktrees сохранены. После доставки требуется coordinator review FAILED/BLOCKED и отдельное correction assignment; следующая задача не открывается.