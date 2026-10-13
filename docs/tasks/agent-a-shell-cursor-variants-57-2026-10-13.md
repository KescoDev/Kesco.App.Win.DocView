# Дополнение А57 — иконки DocView, жизненный цикл, локальный курсор и варианты
Поручение пользователя13.10.2026 11:25 МСК. ACTIVE, исполнитель **А**, прежняя ветка **codex/agent-a-scanner-ui-57-2026-10-13**. Дополняет A57-01…05, не заменяет их. [План57](parallel-scanner-pdf-sql-57-2026-10-13.md).
Координатор просмотрел image(20261013-082148).png: компактные плитки на белом фоне, маленькая иконка над одной строкой даты dd.MM.yyyy, электронная форма с отдельной иконкой и подписью «Эл.форма». Скриншот — visual reference, не доказательство статуса текущего приложения. Порядок на снимке не отменяет прямо заданную пользователем сортировку ниже. Изображение не вносится в Git; конкретные glyphs сверять с legacy read-only ресурсами.

## A57-06 — единая иконка DocView
Взять исходную application icon DocView из legacy resources/ICO, не общую иконку Windows/документа и не новый похожий рисунок. Применить единообразно к заголовкам главного и дочерних пользовательских окон, tray icon и сборке приложения/его taskbar representation. Корректные small/large/DPI варианты из исходного ресурса, без растяжения маленького bitmap.
Один источник ресурса, правильная публикация вместе с приложением; проверять running app/package, не только файл проекта. При необходимости owned native browser/host window icon wiring также у А; internal worker icons не повод менять worker protocol.
Legacy resources только читать/извлекать, без правок baseline/submodule. Сверить отсутствие стандартной/старой иконки после открытия child window и восстановления из tray.

## A57-07 — крестик сворачивает, явный «Выход» завершает
- Крестик **главного** окна переводит его в свёрнутое состояние. Не вызывать application shutdown, close/dispose редакторов/сессии, browser host teardown или потерю текущего документа/несохранённых изменений. Не открывать save prompt только из-за сворачивания.
- Аналогичный пользовательский close request главного окна (Alt+F4/system Close) проходит ту же политику; дочерние формы продолжают закрываться штатно.
- Полное пользовательское завершение только через пункт **«Выход из программы»** главного меню и пункт выхода контекстного меню tray. Оба вызывают одну явную exit command/path, отличимую от обычного Closing.
- Explicit exit соблюдает existing dirty/save/cancel guards, отмену и drain собственных задач/SQL/browser/worker/observer, удаляет tray icon и освобождает SingleInstance. Cancel выхода оставляет приложение рабочим. Не превращать background workers в осиротевшие процессы и не завершать чужие.
- Restore из tray и повторный запуск по SingleInstance возвращают/активируют существующее окно с прежним состоянием. Не создавать новый main window или tray icon на каждый цикл.
- Не блокировать системное завершение сеанса/Windows и не превращать fatal shutdown cleanup в minimize loop. Это отдельные lifecycle причины, не новые обычные пользовательские способы «Выход».
- В UI/tooltip не обещать закрытие там, где действие сворачивает. Проверить X/Alt+F4/minimize/restore/оба Exit/Cancel и цикл нескольких восстановлений.

## A57-08 — ожидание привязано к загружаемой панели
Новое прямое уточнение пользователя заменяет прежнюю глобальную визуальную проекцию DB-WAIT-CURSOR: **курсор Wait только над панелью, где выполняется загрузка**. Над списком документов/деревом и иными незатронутыми панелями обычный курсор; переход на другой документ возможен до завершения старой загрузки.
- Удалить blanket Mouse.OverrideCursor и blanket Window.Cursor/IsEnabled для обычных page/SQL загрузок. Смена glyph сама по себе не решает проблему, если shared busy guard продолжает блокировать выбор документа: проверить фактический ввод и latest selection.
- Operation→panel ownership явный: document list search/read — список; content/image load — viewer; thumbnail batch — полоса миниатюр; signatures — панель подписей; electronic main-load — browser panel. Несколько параллельных операций независимо показывают ожидание в соответствующих областях.
- Каждое фактическое UI-initiated DB обращение по-прежнему сопровождается ожиданием своей панели до реального cleanup; background операция без пользовательской панели не захватывает всё окно. Не приписывать невидимому SQL произвольную панель и не менять central timeout ради cursor.
- Nested/parallel scopes счётчиками/leases, cancellation/exception/close не оставляют залипший курсор. Late completion старого документа не сбрасывает новый panel scope. Cleanup и источник cursor ownership однозначны.
- Навигация на другой документ отменяет/заменяет ненужную прежнюю загрузку и не допускает публикации устаревшего frame/подписей/form. Actual commit/save операции сохраняют свои необходимые dirty/leave guards, это не разрешение прервать подтверждённую запись ради мгновенного selection.
- Курсор над native browser HWND должен отражать только scope браузерной панели, а не глобальный SQL любой другой области. После main document load автономный SignalR connect/reconnect/heartbeat не создаёт ожидание, как ранее согласовано.
- Existing common diagnostics/DatabaseActivity сохраняются для central SQL accounting. **Узкое исключение frozen policy:** А разрешено менять DatabaseWaitCursor и его UI/composition/native projection, при доказанной необходимости additively расширить owner routing общего DatabaseActivity (у А), сохраняя существующий counting/cleanup contract и ABI для Б. DatabaseAwareDeadline/CommandTimeout120 остаются frozen. Б эти shared files не редактирует.
- Не разносить ad-hoc курсоры по каждому обработчику без общего panel-scope механизма. Source producer hooks Б — через minimal exact handoff, совместимые existing signatures сохранить. Нельзя вернуть per-thumbnail access/version/copy SQL.

Проверки: искусственно медленные viewer/SQL/signatures/browser load, свободный выбор другого документа в списке, одновременно две разные панели, success/error/cancel/close/stale completion, native HWND и SignalR idle. Проверять актуальный курсор над каждой областью и фактическую навигацию; backend lease count и cursor отдельно. А не объявляет B keyboard state fix выполненным одной сменой cursor.

## A57-09 — панель выбора вариантов как на legacy reference
Пять типов в этом scope:
1. Основное изображение TIF — исходная соответствующая legacy иконка.
2. Основное изображение PDF — отдельная исходная PDF/main иконка.
3. Обычное/неосновное изображение TIF — обычная image иконка.
4. Обычное/неосновное изображение PDF — обычная PDF иконка.
5. Электронная форма — отдельная legacy иконка.
Формат и main flag определять из действительных metadata/main image ID, не по позиции в списке/расширению caption. Остальные legacy icon combinations пока не реализовывать «заодно», существующие обработчики не удалять.

Плитка: маленькая исходная иконка сверху, **одна дата создания/сохранения изображения** ниже, формат dd.MM.yyyy по показанному reference; без второй даты, времени, текстового описания типа или имени файла рядом/под иконкой. Main/secondary различие видно по иконке. Электронная форма: иконка + «Эл.форма», без выдуманной даты.
Дата именно image creation/saved timestamp по legacy контракту (SavedAt/Сохранено при подтверждении mapping), не ModifiedAt и не дата документа. Missing date не подменять сегодняшней; диагностировать корректно.
Сортировка изображений по этой дате **по убыванию**, stable tie-breaker при одинаковой дате. Электронная форма **всегда после всех изображений**. Повторная сортировка/resize не меняет выбранный variant ID и не запускает новый просмотр.
Компактный ListView/tile layout на белом фоне, перенос по ширине, legacy selection/focus indication и доступные tooltip/accessibility. Не возвращать текстовые вкладки. Существующее расположение signatures/header splitter и новые A57-04 visibility правила сохраняются.
Проверить все5видов, одинаковые/разные даты, PDF+TIF, main не самый новый, отсутствие electronic, только electronic, много плиток/узкое окно, keyboard selection и refresh. Сопоставить screenshots actual WPF с исходными legacy glyphs и описанием reference.

## Сдача и границы
В общий report А57 добавить A57-06…09, inventory icon/window routes, close/exit matrix, panel cursor ownership table,5типов/date/order evidence. Публиковать обычным commit в своей ветке, integration/ветку Б не менять. Нового отдельного branch/отчётного цикла не требуется.
А owns lifecycle/tray/icons/application resources/csproj/composition и UI panel cursor. Б owns thumbnail/navigation state/SQL optimization; проинформирован companion дополнением. Shared API изменения только совместимые/additive и через точный handoff; не merge moving refs.
Факсы paused, protected host не читать/менять, local/untracked сохранить, default Managed/cacheOFF/schemaOFF/legacy DB contracts/SQL120 прежние. Actual Windows evidence отдельно от source/fixture; нет Full/corpus/soak.
