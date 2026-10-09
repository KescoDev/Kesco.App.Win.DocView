# MERGE-VAL-05 — exact merged-source validation

09.10.2026, агент А. **SUCCESS_SCOPED; coordinator review requested.** В проверенных merge-пересечениях product defects не обнаружены. Это focused runtime-проверка, не полная приёмка B13–B18 или production workflows.

Source commit **`0c9df0a4fbce1d2b2d5b133edc0ca259cd100c40`**, tree **`1a48d800df570f753b654fa7ac051e96fd6b88b5`**. Source проверен в отдельном detached worktree `C:\docView_migration\dv-mv05`; tracked diff и status после проверки пусты. Integration checkout переключён на `codex/docview-rewrite` и обновлён fast-forward до coordinator task `b27bde2`. Отчёт публикуется отдельно в `codex/agent-a-b15-b18-completion-2026-10-08` поверх task update `a88344e`; integration не коммитилась и не пушилась.

Полные fingerprints, результаты и безопасные receipt metadata: [agent-a-merged-validation.json](agent-a-merged-validation.json). Raw screenshots/TRX/logs и изолированный harness остаются вне Git: `%TEMP%\DocView-MV05-0b1c845b85d64735ab188dc98775b294`. Никаких пользовательских документов или внешних endpoints в fixtures нет.

## Сборка и focused contracts

Windows 11 build 26200, PowerShell 5.1.26100.9444, SDK 10.0.401, session 3. WPF Release build: **0 warnings, 0 errors**; вместе с ним собраны связанные Imaging.Worker и Browser.Host. Invocation supervisor и окончательный private probe: **0 warnings, 0 errors**. DLL/probe/supervisor fingerprints записаны перед каждым из трёх принятых итоговых GUI-прогонов.

**22 focused tests PASS, 0 failed, 0 skipped**: PreviewTests, OwnedWindowLifetimeTests, OwnedFeatureActionTests (18); три metadata/variant image-context теста DocumentViewerContentTests и LazyHistoryReconnectOwnsOneSubscriptionAndDuplicateEventsOnlyInvalidateOnce (4). Несуществующее имя MailHistoryTests в первом OR-filter не создало пропусков: фактические matched test names перечислены в JSON. Не запускались полный suite/316 tests, schema checks, benchmark или вся59-window matrix.

## MailHistory visual + releaseSource

Сверка с A `0c19c6b` показывает единственное изменение MailHistoryWindow: optional `Func<ValueTask>? releaseSource` и его передача в OwnedFeatureWindow. Visual/accessibility body А сохранён.

Окно создано через **MailFeatureFactory.CreateHistory** с синтетическим readonly conversation source. Реально показаны пустой lazy контекст и загруженные conversation/body/attachment; проверены native HWND capture, minimum layout, Tab/ShiftTab и UIA peer metadata. Подключена одна принадлежащая модели subscription. До явной загрузки Reads=0; затем Reads=1, MessageReads=1.

Закрытие через B15.HistoryClose остановило subscription до releaseSource. Callback намеренно ожидал конечный test gate; два повторных Close во время ожидания не запустили его снова. После освобождения gate фактически закрыто HWND; повторные Close и DisposeAsync модели также не повторили callback. **ReleaseCount=1, subscriptions=0.** Отдельно реально открыто и закрыто окно через factory без optional callback.

## Thumbnail context

Существующий B ThumbnailContextProbe использован как основа private probe; продуктовые views/models не изменялись. Actual WPF DocumentContentSurface и DocumentEditorSurface, synthetic metadata/pixel renderer и существующий EditingFixture. Это native desktop-проверка visibility/layout, не native TIFF/PDF decoder test.

**20/20 фаз PASS**. Lane и splitter скрыты при startup/no image, Clear, data-only и electronic variant; image возвращает их согласно пользовательскому toggle. Ширина183 сохраняется через refresh/clear/смену variant. Toggle OFF сохраняется после data-only→image; ON возвращает прежнюю ширину. Второе независимое окно сохраняет собственные toggle/width124. Editor metadata barrier: lane отсутствует до проекции, затем появляется; width191, OFF через navigation и восстановление ON подтверждены.

После переключения на electronic данные может сохраняться последнее ActualWidth у скрытого ancestor до нового layout; проверены Collapsed lane/splitter и нулевая заданная ширина. Видимой пустой полосы нет. Native captures записаны для всех20 фаз. Editor metadata snapshots не являются приёмкой завершённого page decode или общего editor layout.

## Save/options и output

Реально открыты PrintWindow через существующую DemoFeatureEntryComposition→PrintFeatureFactory (с explicit synthetic ports), CatalogPreferencesWindow Grouping/DocumentDate и DocumentColumnsWindow по актуальным constructor seams. Проверены layout, native keyboard/focus, default/cancel metadata и actual close; write callbacks не вызывались. Print settings и footer доступны при minimum size; ограниченная высота settings обслуживается штатным scrollbar. Printer submission/preview/export не запускались.

DocumentSaveWarningWindow открыт через **DocumentSaveInteraction.ConfirmAsync** с допустимым MissingDate: native Escape возвращает false и закрывает окно. Второй prompt имеет безопасный IsDefault на Cancel; native Enter при фокусе на этой кнопке возвращает false. Фокус на affirmative action не должен игнорироваться ради default cancel.

DocumentSavePageSelectionWindow создан с detached двухстраничным graph; вызван существующий ChooseAsync/owned-close seam. Native Escape не создаёт Selection, actual Closed наблюдён; повторный CloseOwnedAsync завершён. Полный native Save UI/SQL submission не запускался. Отражение использовано только для вызова существующих internal constructor/method seams и readonly наблюдения; handlers/private model state не подменялись.

Итоговые принятые прогоны: **35 owned native HWND captures при96 DPI, 11/11 native keyboard audit states**. Это35 состояний, не35 разных окон. По representative captures визуально проверены history rows/body/attachments, minimum Print footer, warning/buttons, catalog group/date, columns, subset chooser, empty/restored/toggle/independent thumbnail lane. Supplementary raster renders не объявляются native high-DPI evidence.

## Первые ошибки и повторные прогоны

Первый GUI merge-прогон `merge-5b9e6d7da9924008a6cf3658bb56f3e4` завершился exit1: probe передал MissingPersons как подтверждаемое предупреждение, хотя продукт правильно отклоняет blocking issue. Probe затем выбрал partially constructed Window, не наблюдая faulted ConfirmAsync task; observer получил ArgumentNullException. Исправлен только private fixture input; остальные успешные cases этого прогона не скрыты.

`merge-f3972898baa0472e96418fc0d0bf25d6` также сохраняется как harness FAIL: Enter послан после Tab traversal без выбора цели; affirmative button получил действие, а harness ошибочно ожидал default cancellation. В исправленном probe отдельно выбирается безопасная default Cancel. Production IsDefault/handlers не изменены. Ранний private harness build имел два CS0649 warnings; ещё один setup build получил CS0117 из-за отсутствующего нового ThumbnailCapture helper. Все первые logs сохранены; окончательный build чистый.

Приняты только отдельные pinned invocations: `merge-0cd09dd7a440438bbfeb40747527c978`, `thumbnail-c5142b65a25a4f87a247dd8ff02ae30c`, `save-pages-6192029d55f040749ba313720f21afd4`. У всех actual normal exit0, forced cleanup=false и mutex returned. Первые FAIL не переименованы в PASS.

## Команды и владение

Сборка/тесты из source worktree; `$evidence` обозначает private root выше. stdout/stderr сохранены в отдельных logs.

```powershell
dotnet build src/DocView.Presentation.Wpf/DocView.Presentation.Wpf.csproj -c Release --nologo
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --filter 'FullyQualifiedName~PreviewTests|FullyQualifiedName~OwnedWindowLifetimeTests|FullyQualifiedName~OwnedFeatureActionTests|FullyQualifiedName~MailHistoryTests' --logger 'trx;LogFileName=focused.trx' --results-directory "$evidence\tests" --nologo
dotnet test tests/DocView.Tests/DocView.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~DocumentViewerContentTests.ImageContextUsesMetadataDuringPendingDecodeAndClearsForDataOnly|FullyQualifiedName~DocumentViewerContentTests.VariantSwitchAndExternalRefreshPreserveIndependentViewportAndClearRevokedPixels|FullyQualifiedName~DocumentViewerContentTests.RemovedSelectedVariantUsesExplicitDataFallbackWithoutInventingMainImage|FullyQualifiedName~MailWorkflowTests.LazyHistoryReconnectOwnsOneSubscriptionAndDuplicateEventsOnlyInvalidateOnce' --logger 'trx;LogFileName=context-mail.trx' --results-directory "$evidence\tests" --nologo
dotnet build tools/validation/ui-unification/Supervisor/DocView.UiUnification.Supervisor.csproj -c Release --nologo
dotnet build "$evidence\probe\probe.csproj" -c Release --nologo
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$evidence\Run-Gui.ps1" -Mode merge
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$evidence\Run-Gui.ps1" -Mode thumbnail
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$evidence\Run-Gui.ps1" -Mode save-pages
git diff --exit-code
```

Supervisor задаёт уникальный Local invocation mutex, job и90-second deadline, допускает только собственного child через stdin; outer wrapper ждёт конечный exit. Все девять GUI invocations завершились, собственных процессов по PID+starttime+SessionId осталось **0**, все mutex освобождены. Повторно использованный Windows PID14084 различён по starttime. Чужие CommandLine/processes не обследовались и не завершались. Global/shared admission отсутствует. Product/Guard/SQL/schema/config не менялись; cache default OFF. Незакоммиченный пользовательский DocumentEditingHostService.cs сохранён, SHA256 `3EBE6FE72D69E16CE8ACE151578C25E84B334C952D39A038AB8C54FDDE48A9AA`.

В scoped задании блокеров не осталось. Native DPI120/144/192, paired legacy, ordinary operator/ACL, production archive save и EWS/devices/printers/UDC/fax USER_DEFERRED остаются вне этой приёмки. После публикации требуется coordinator review; следующее product задание не начиналось.
