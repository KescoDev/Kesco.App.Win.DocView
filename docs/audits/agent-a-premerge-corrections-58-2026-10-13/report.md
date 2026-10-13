# A58 — итоговая проверка перед merge

Статус: **SCOPED_READY_FOR_COORDINATOR_REVIEW**. R58-01 и R58-02 реализованы и проверены в доступной области. Независимых незавершённых исправлений А по A58 нет. После публикации этого отчёта А ожидает review координатора; integration merge и новая поставка не выполнялись.

## Источники и точность снимка

- Задание: [PREMERGE-CORRECTIONS-58](../../tasks/agent-a-premerge-corrections-58-2026-10-13.md); последнее уточнение координатора `e54f91ce8adb8fe312cdfb18b187635307685059` и [review Б58](../premerge-review-58-2026-10-13/agent-b-final-review.md).
- Финальный source/helper А: **`ef63e9fe`**, полный SHA в [report.json](report.json). Product А: `d501e429b056f21614de4012a0362c23984444b0`; последующий ef63 добавляет только проверку реальных standalone native workflows.
- Финальный source/helper Б: **`6722a1f8c394a38494937ad2d526c72dccef6e4f`**; reviewed report `07362c5bb59611ed677d33fa6c16449632ae12a9`. Между этими B pins нет изменений src/tests/tools.
- Combined tree: **`a0f4a9c76dc62dbc8a8ae7fd3ef44b6caafebe85`**. [Manifest](evidence/overlay-manifest.json) содержит pins, список файлов и Git blob identities. Снимок собран в собственном временном checkout с frozen B blobs; это **не проверка чистого собственного HEAD**. Чужие product edits в commits А не переносились.
- Checkout исходно detached на A1a9, поэтому встроенный assembly SourceVersion сообщает `1a9b5379...`. Он не определяет проверенный исходный состав: авторитетны manifest и combined tree. Browser proof проверял product A d501 + B6722 до добавления только нового A GUI helper; его manifest сохранён отдельно.
- Protected editing host не читался, не хешировался и не изменялся вручную; его identity получена только из Git metadata. User untracked файлы сохранены.

## R58-01: подтверждённое удаление и обновление наложений

Реальный composition callback подписи подключён к typed notification producer и consumer главного окна. Подтверждённые receipts хранятся отдельно от coalescing очереди, поэтому full reconciliation и переполнение очереди не теряют overlay hint. Смешанный batch сохраняет полный маршрут обновления источников. Main, отдельные document windows и открытые picker previews используют собственные актуальные origin/document/image.

Занятые и неактивные views откладывают обновление до готовности. Смена источника или изображения исключает позднюю публикацию в другой scope. Ошибка после подтверждённой mutation оставляет статус и возможность явного повторения только redraw; Remove повторно не вызывается. После отмены диалога dirty draft сохраняется и тот же draft не вызывает цикл повторных запросов. Во время уже начатого owned review деактивация main диалогом не отменяет собственную фазу уведомлений.

Проверены composition → queue → actual WPF surface → составленный полный кадр, удаление пикселей штампа, signature row reload, сохранение страницы/разрешения/display mode, busy/inactive replay, full coalescing, mixed invalidation, ошибка/повторение redraw, поздняя отмена и независимые child/picker origins. Pure overlay сохраняет base thumbnail frame identities и число декодирований. Код сохраняет scroll через существующий capture/restore API; отдельная количественная проверка ненулевого scroll/zoom и ROI не выполнялась.

Dirty case использует настоящий локальный TIFF и product image worker, а разрешённый IEditorViewLifetime fixture bridge привязывает его draft к тестовому archive view для проверки существующего pane owner API. Это проверка dirty Cancel/defer, **не доказательство production admission архивного черновика**. Protected host для этого не требовался. Mutation service и архивные read ports синтетические; production SQL writes отсутствуют.

## R58-02: локальное ожидание и владельцы панелей

Регистрация Browser до создания display добавлена в ElectronicFormWorkflowWindow и найденный standalone EmployeeProfileWindow. Picker имеет собственную List регистрацию. Освобождение происходит после завершения owned operations/display/browser. Повторная регистрация одной панели отклоняется; native projection на Loaded повторно определяет фактического visual/logical parent и при dispose снимает только собственное ожидание.

Actual list/scanner/picker consumers маршрутизируют работу внутри выполнения очереди. Подключены frozen B producer routes, включая initial/type/contract/child discovery и reauthorization в List, preparation/open/observation в Browser. UI busy=false не снимает live SQL lease до reader cleanup. Нерелевантные панели доступны; глобальный OverrideCursor не используется.

Проверены actual main/child creation VMs с управляемым read port; дополнительно main и child **реальные ElectronicFormWorkflowWindow → ElectronicFormDisplay → NativeBrowserView → MSHTML subprocess**, с задержанным loopback HTTP ответом. Ожидание находится только на Browser, после Loaded сохраняется при live SQL lease, фактический native parent разрешается в правильный panel, закрытие дожидается owned browser и отсоединяет content. EmployeeProfile lifecycle проверен исходниками/сборкой, отдельный runtime profile сценарий не выполнялся.

## Native icons

Точный patch из B reviewed pin применён к обоим browser csproj: исходный ICO как ApplicationIcon и EmbeddedResource с LogicalName `DocView.Browser.Icon`. На combined product прошли сборки обоих host и runtime проверки small/big иконок реальных MSHTML owner/popup HWND. CEF host собирается; **Chromium runtime NOT_RUN**.

## Итоговые проверки

| Проверка | Результат | Evidence |
|---|---|---|
| Focused tests на финальном A helper + B6722 | **225/225 PASS**, failed 0, skipped 0 | [TRX](evidence/tests/premerge58.trx) |
| WPF GUI, actual main/child/picker, native standalone workflows, own worker/UNC | **91/91 PASS** | [GUI JSON](evidence/gui/gui57.json) |
| Native browser proof, MSHTML input/error/URL/SignalR fixtures, HWND icons | **61/61 PASS** | [Proof JSON](evidence/browser/proof.json) |
| WPF, image worker, LegacyHost builds | **PASS** при финальном GUI запуске | own TEMP launcher output |
| CEF Host build | **PASS** при BrowserProof запуске | own TEMP launcher output |

Все три окончательных запуска: deadline 300 s, normal exit, no forced cleanup, whole owned process tree proven, pipes drained, mutex returned. Наблюдалось соответственно 5/22/28 собственных процессов. GUI завершился с DatabaseActivity ActiveCount=0 и GlobalWait=null. Сводки supervisor и release сохранены рядом с каждой evidence. Чужие процессы не завершались.

Исторические strict-origin unit assertions запускаются с explicit policy только в owned test child; его environment восстанавливается в finally, product default не менялся. Managed остаётся default, cache OFF/schema checks OFF, SQL120/DatabaseAwareDeadline без изменений. Protected/paused fax scope сохранён. Полный suite, soak, production SQL/UNC, реальный домен и hardware input не заявляются: native input proof использует фактические HWND/posted messages.

Оставшийся gate этого пакета — **review и решение координатора о merge**. Внешние acceptance gates прежних заданий и Chromium runtime этим отчётом не закрываются. Неудачные подготовительные прогоны сохранены в собственном TEMP; окончательные результаты выше взяты только из перечисленных успешных запусков.
