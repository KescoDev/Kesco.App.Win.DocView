# A56 — thumbnail SQL и итоговая проверка A55

**READY_FOR_REVIEW_SCOPED**, `codex/docview-rewrite`, assignment56 revision2. Проверенный source/package **b2569b9520ef19d2106c09d45bdd96bc196298ff**, tree **272c6132da51c0ec78d3429a60edbe4e00639954**. Последний product commit4b26f7f6; последующие b746dabc/b2569b95 меняют test fixture/tools. Native163 compiled на b746dabcef17d99fa43b89cabe8c3127afc3b70f/tree0a7245db62604e0914e67d41e3c3926156ff8da4; остальные final checks на b2569b95. Product source между этими pins идентичен. Отчётный commit поверх pin меняет только документы.

Baseline — отдельный detached checkout **4fa7a8ee77b02adfbe5f21d838fff2f57a64ef81**, tree **acebe7a207c5b82b7933e3ad699d9340b695b8ac**; product source совпадает с merge55 fc66573c. В baseline перенесён общий measurement harness, без product изменений. Пять baseline повторов не заменены историческими логами.

## Реализация и инвалидация

До: viewer thumbnail miss проходил4 Content.ImagePage +1 Content.Copies на страницу; cache-hit повторно проверял доступ. Editor miss/reappearance тоже использовал общий authority path. После:

- При выборе изображения viewer готовит разрешённый metadata/source/copies snapshot и разделяет pending image-load. Full-page before/after guard сохранён. Поэтому общий viewer image-load теперь имеет постоянные **6 SQL вместо4**: отдельная thumbnail preparation плюс прежние full-page проверки. Цена не растёт с количеством миниатюр.
- Недостающие physical-page rotations — один bounded parameterized set SELECT из существующего view, операция Content.ThumbnailRotations; не N SELECT. До SQL нормализация/дедупликация и максимум128. Demand с prefetch до130 делится на chunks128. SQL2008R2-compatible CONVERT(int) исправляет фактическое tinyint представление page numbers на стенде.
- Только полностью успешная выборка устанавливает rotations, отсутствие строки=0. Ошибки/отмена/невалидные строки не создают нули. Overlap разделяет pending read и запрашивает только missing pages. Failed group отмечается один раз для этой admission; здоровые кадры сохраняются.
- Thumbnail render/cache-hit/publish используют подготовленный source и sparse rotations, без повторного access/version/copies SQL. Base-only purpose явный: annotations/DB stamps/draft overlays не читаются. Physical source integrity checks сохранены.
- Editor rotation cache связан с исходной physical page/artifact; stored rotation сочетается с own draft transform, output geometry соответствует результату. Reorder/delete не перенумеровывают DB identity. Local/imported pages без archive identity не создают SQL.
- Source/context change/force refresh сбрасывают viewer generation/snapshot; поздний ответ не публикуется. Editor explicit refresh/document notification сбрасывает rotations/base thumbnail frames; message/read-only notification проверяет authority, сохраняя base cache. Revocation/source change сохраняют frozen/closed contract. Polling не добавлен; доставка существующих уведомлений зависит от среды, потерянное уведомление не компенсируется per-thumbnail SQL.
- Passive thumbnail без изменения immutable state не публикует duplicate version. Resize прежнего visible set сохраняет PageFrame/WPF bitmap references. Full/mutation/write-confirmation contracts и central120/cursor/deadline API сохранены.

## Пять baseline/fixed повторов: actual SQL и Native worker

Actual SqlDocumentContentReader, viewer/editor VMs, physical source copies и Native worker на доступном200-page archive image. Cold означает пустой клиентский rendition cache, **не** OS/SQL cache reset. ScrollOverlap меняет0..5 на4..9, четыре новые страницы. WarmReturn возвращает подготовленные страницы. Все100 baseline+fixed phase samples Ready=true, errors0/cancellations0. Read-only, без архивных writes.

| Маршрут/фаза | SQL до→после за повтор | Decode после | До mean/max, ms | После mean/max, ms |
|---|---:|---:|---:|---:|
| Viewer ImageLoad | 4→6 | 0 thumbnail | 730.88/2420.17 | 726.64/2329.03 |
| Viewer Cold6 | 30→1 | 6 | 180.52/230.81 | 121.17/183.95 |
| Viewer ScrollOverlap | 20→1 | 4 | 117.27/153.82 | 69.60/84.28 |
| Viewer WarmReturn | 4→0 | 0 | 10.26/12.97 | 0.67/1.69 |
| Viewer SamePagesResize | 0→0 | 0 | 0.18/0.35 | 0.12/0.26 |
| Editor ImageLoad | 7→7 | 0 thumbnail | 589.19/817.72 | 592.78/729.31 |
| Editor Cold6 | 36→1 | 6 | 1603.12/1729.50 | 1556.24/1772.14 |
| Editor ScrollOverlap | 24→1 | 4 | 1057.89/1140.75 | 1033.17/1138.20 |
| Editor WarmReturn | 24→0 | 0 | 51.44/67.29 | 2.27/3.69 |
| Editor SamePagesResize | 0→0 | 0 | 0.22/0.44 | 0.17/0.26 |

New groups имеют только Content.ThumbnailRotations1: **0 ImagePage/Copies/property rechecks**. Warm/resize0 SQL/0 decode; resize сохраняет references. Cold editor остаётся в основном worker/file pipeline: localhost SQL reduction не даёт сопоставимого cold decode ускорения. Пять коротких повторов не являются общим benchmark/обещанием скорости в домене; startup/JIT/order/cache эффекты не устранены.

Actual frozen DatabaseWaitCursor подключён в WPF probe: реальный rotation batch наблюдал Wait, после cleanup cursor восстановлен, DB activity0. Actual DocumentContentSurface с реальными SQL/worker прошёл fit-width/fit-height/fit-page/percentage/возврат fit-width; full frame и miniatures готовы, scrollbar events конечны. Это actual surface/ports, **не** acceptance всей MainWindow DB composition/реального домена.

## Причина зависания и GUI48

Первоначальный A55 GUI48 и diagnostic runs действительно зависали и закончены finite supervisor, не PASS. Managed stacks показали повторные DataGrid folder resets. LocalFolderSession теперь сохраняет Entries/nodes без changed callback при неизменной complete metadata; unrelated JSON writes покрыты регрессией. Fixture вынесен из phase/log directory, watcher не наблюдает свой heartbeat. Это убрало лишний UI churn, но не закрыло зависание.

Bounded layout ring подтвердил **Auto scrollbars + FitWidth feedback**: viewport376×369 ↔359×352, content359×359 ↔376×376. Более21 000 событий на48-й странице, revision1/frame отсутствует; изменяющийся demand снова отменяет annotation/render work. Это layout starvation; native TIFF/SQL failure не подтверждены.

Исправление [DIV-184](../../legacy-divergences.md): viewer/editor выбирают fit-mode bars по unobstructed panel bounds, независимо от предыдущего bar state. FitWidth фиксирует vertical reservation при исходном overflow и отключает horizontal; FitHeight симметрично; FitPage отключает обе. Percentage/physical сохраняют Auto. Policy обновляется при resize/page/mode. Узкая пороговая область может сохранить видимый пустой track ради устранения цикла.

**Final pinned Native GUI48 PASS**: actual MainWindow/local editor,48-page8×8 TIFF; unchanged demand/resize0decode, PageFrame/WPF bitmap references сохранены; все6 resize/scroll/first-last navigation steps; затем full page/visible miniatures готовы. Четыре смены fit/percentage прошли; source hash неизменен, draft clean, normal close. Own38 processes, whole-tree/retained/pipes=true, forced cleanup=false, Local mutex returned. Маленький synthetic fixture проверяет lifecycle/layout, не mega performance.

## Регрессии, поставка и остатки

**Native163/163 и Managed163/163 PASS, skipped0**. Selected geometry/fit, LocalFolderSession, ThumbnailSql56, viewer/editor/session/render/cache/budget/save-dispatch/SQL-receipt filters. Проверены overlap/in-flight, stale source switch, SQL error/cancel без default0, stored+own rotation/reorder/refresh/local pages, bounded failure/cooldown/drain и прежний full/write authority. Исправлен stale test expectation zoom decode: source zoom уже менял только display scale. Intermediate tinyint failure, bitmap-equivalent expectation, три geometry fixture compile errors и initial-empty-viewport harness race сохранены в private evidence; окончательные результаты их не скрывают.

Поставка: **C:\docView_migration\publish\DocView-Native-A56-b2569b95\DocView.exe**, adjacent ZIP. Windows x64, SDK10.0.401, private shared.NET10.0.12, libtiff4.7.2 ABI1. Distribution661234029bytes, ZIP282634074bytes. Четыре SingleFile apphosts и один Runtime; CEF/native assets физические, папку сохранять целиком. DeploymentProbe отсутствует. **12/12 actual published-worker PASS**, package manifest повторно проверен после smoke. Hashes/receipt в JSON. Published MainWindow EXE smoke не выполнялся; receipt SmokeTested=false сохранён, GUI проверял compatible source build.

Все final supervisor invocations normal exit, whole-tree/retained/pipes и Local mutex release. Diagnostic deadline failures имеют forced owned cleanup и отдельно записаны в JSON. Чужие процессы/данные не трогались. Protected host и три frozen blobs совпадают с исходными (host только index metadata), untracked user files сохранены. Default Managed/cacheOFF/schemaOFF, raw/logs/10MiB/console/SingleInstance сохранены.

Остаточные gates: original historical dispatcher incident не отождествлён с fit loop; real domain/foreground/forms/mega-corpus acceptance не запускался. Четыре первоначальных A55 standalone archive/worker opt-in tests остаются skipped по точной причине в [A55](../agent-a-postmerge-55-2026-10-12/report.md); fax/close122 paused. Production save/full audit acceptance не заявлены. A55 GUI48 gate закрыт новым pinned PASS, не переименованием прежних failures.

Raw SQL/user content/credentials/layout logs не внесены в Git. Private paths/hashes, individual numerical samples, source/backend pins и final/diagnostic receipts — [report.json](report.json). После обычного push — stop for coordinator review.
