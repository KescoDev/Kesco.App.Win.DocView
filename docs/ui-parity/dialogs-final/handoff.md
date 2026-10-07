# B-UI-04 — актуальный follow-up B04-R1

Координатор принял визуальный пакет только в 96-DPI SOURCE_REFERENCE_ONLY scope
в review `52915a389cfe70b8425d0f2014b323e51b709156`. B04-R1 реализован и прошёл
14 focused guard checks; ответ исполнителя готов к review. Подробности, точные
SHA и пределы проверки — в [B04-R1 handoff](r1/handoff.md) и
[focused-result.json](r1/focused-result.json). Product `651c11c` и evidence
`2192fce` сохранены. BUI04-A-CLOSE-01 остаётся у А, picker frozen.
Новых GUI/SQL запусков нет. Первоначальный отказ при нечитаемом native inventory
сохранён отдельно; успешные guard tests не доказывают доступность всего стенда.
После публикации — ожидание review и опрос своей ветки раз в 15 минут.

Далее сохранён исторический handoff исходного visual package; его статусы и
runtime receipts относятся к прежним запускам, до B04-R1.

# B-UI-04 — пакет локальных визуальных правок для review

Последнее указание пользователя разрешило публикацию в `codex/agent-b-legacy-ui`.
Получены coordinator updates5610ef2/cc2bc74 и объединены обычным mergee032d7b.
Нового задания для Б нет; revision5 сохранён. Уточнение preflight после каждого
acquire применяется перед следующим GUI/SQL запуском. После этих docs-only
updates GUI/SQL не запускались, старые проверки не повторялись. Текущий статус
публикации и remote verification — в [publication.json](publication.json).

Обработаны31 назначенные View: изменены9, остальные22 сохранены с конкретным
обоснованием в [assessment.csv](assessment.csv). Пакет готов для review в пределах
визуального задания. Это не ACCEPTED и не подтверждение полной production parity.
Жизненный цикл выбора документа имеет воспроизводимую блокировку владельца А.

Продукт и инструменты: `651c11c597447a40b71d83008df420515fe89bf0`.
Неизменяемый снимок доказательств: `2192fce73b03a1d5ab7afdb2814574dcc4be38af`.
Основа задания: `4ad341e5e4eb07ecdfc803c47059d31c038ba671`, whitelist revision5.
На момент первоначального handoff публикация была **LOCAL_ONLY**: предоставленные
тогда AGENTS.md запрещали push. Это историческое ограничение отменено новым прямым
указанием пользователя; текущая публикация учитывается отдельным receipt.
Предыдущие опубликованные доказательства и172 исключения сохранены.
Опрос только `origin/codex/agent-b-legacy-ui` после этого пакета — раз в15 минут.

## Что исправлено

- Хранилище: существующий статус получил28px и перенос; исходный292×273 client,
  кнопки и paging сохранены. Сообщение недоступного исходного хранилища читается
  целиком. Дерево уменьшено до207px, virtualization/read limits не менялись.
- Печатные формы: статус занимает всю ширину отдельной строки; actions ниже.
  В минимальном240×240 client сохранились фильтр, оба scopes, списки и кнопки.
  Footer60px — осознанная визуальная адаптация существующего bounded-client
  статуса, а не утверждение точного совпадения с legacy footer34px.
- SaveAs/QueryName/SingleCatalog: место для двух строк существующих ошибок и
  статуса; исходные client размеры, поля, default/cancel и порядок сохранены.
  Сообщения и бизнес-валидация не переводились и не заменялись.
- Шесть семейств локальных ContextMenu теперь явно получают шрифт владельца11.
  Набор и порядок команд, handlers и enabled predicates не менялись. У новых
  paging-menu нет точного legacy аналога; это согласованная плотность адаптации.
- SharedAccess: уже разрешённое имя сотрудника занимает до трёх строк/40px,
  затем остаётся bounded excerpt. Binding, доступный full name, колонка доступа,
  подтверждённый checkbox и немедленные write-команды сохранены.
- FolderMove: существующий accessible replacement получил font11, control
  background, margin8 и кнопки23px. Это **APPROVED_REPLACEMENT /
  SOURCE_REFERENCE_ONLY**: отдельного matching legacy move-окна нет.

Employees/Persons hints уже имели Microsoft Sans Serif11; шаблон, scroll bindings
и горизонтальный доступ к длинным подписям оставлены. FolderRules при423×300
показывает длинный путь, список, статус и actions без пересечения. RuleEditor,
RuleApply и остальные готовые редакторы сохранили прежние source-shaped layouts,
gap chooser fix и inherited disabled/name policy. Их прежняя матрица не повторялась;
точное обоснование и ссылки источника есть для каждой из31 View в assessment.

## Фактическая проверка

Focused `dotnet format` и verify для9 View и собственного probe — PASS.
Release WPF build — PASS,0 warnings/errors.68 существующих portable тестов по
шести затронутым семействам — PASS,0 failed/skipped. Полный2141 suite не запускался;
SQL/schema/column проверки не запускались. Сборка referenced SchemaGuard assembly
в тестовом проекте не является запуском проверки схемы.

Main18 + supplemental3 состояния завершились до/после нормальным host exit0;
zero mutation-port calls, SQL не использовался. Native Tab/Shift+Tab проверил
Name→Save→Cancel→Save→Name с проверкой фактического фокуса. Native Enter вызывает
настоящую QueryName validation; Escape использует настоящие cancel/popup routes.
SaveAs error задан через публичный SaveQueryAsync: **HOST_PUBLIC_CONTROLLER_VALIDATION**,
поскольку реальная пустая Save кнопка disabled. Это не успешная попытка native Save.
Хранилище закрыто через собственный HWND WM_CLOSE с открытым native ContextMenu;
проверены фактическое исчезновение окна и отсутствие native popups.

Просмотрены64 исходных native PNG:31 before,31 after и2 первоначальных failure/
preset снимка. [comparison.csv](comparison.csv) содержит31 пары, из них29 относятся
к успешно завершённым21 состоянию. Две picker пары — **capture only / closure FAIL**.
Сопоставлены owning client/DPI, common-control availability и menu captions/order/
predicates. Число realized row IDs может уменьшаться вместе с viewport; это не
изменение load limits. Popup auto-size меняется со шрифтом и не объявляется равным.

Before — приватный immutable Release snapshot исходника62d0aed; все `src` между
ним и4ad341e идентичны. Checkout при before capture был dirty, поэтому SHA его HEAD
не выдаётся за SHA сборки. After — clean tracked651c11c и новая Release сборка.
[Manifest](../evidence/b-ui-04-completed-dialogs-20261007/manifest.json) и receipts
сохраняют DLL/tool attribution. Все кадры при native DPI96; after popup bounds
проверены в native working area1920×1032.125/150/200 setup недоступен; системные
настройки и PNG не менялись. Matched legacy executable нет: **SOURCE_REFERENCE_ONLY**.

Общий `Global\DocView.AgentAB.StandLease` удерживался на весь GUI интервал,
независимый supervisor имел720s deadline/90s step, driver8s. Чужие процессы не
закрывались. Финальные lease receipts подтверждают отсутствие своего процесса
при release;3 final hosts: два normal exit0 и один failed picker. Ранний before
picker wrapper ещё не сохранял release receipt; нормальное завершение ему не
приписывается. Все первые failures сохранены в typed failures receipt; закрытие
picker не исправлялось ослаблением assertion или подменой lifecycle.

## Передача и открытые границы

[Точный запрос владельцу А](requests-to-a.md): SearchDocumentPickerWindow.OnClosing
повторно вызывает Close при синхронно завершившемся drain. Исходная и итоговая
сборки падают после настоящего native Documents menu. Нормальный application/
borrowed-preview route здесь не проверен; People/Links menus имеют только source
review. Шрифт их существующего построения исправлен локально, lifecycle не менялся.

Legacy pin: app/root `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`, Document component
`cde65781b44a50b6abeef150baec2e23688e6cbd`, Win component
`c745f94502d1e9129b499b00e6842abab8ee1d1a`. Exact class/Designer/resx и component
SHA для изменённых семейств перечислены в assessment; это ссылки на source.

139 inventory IDs сохранены; новые статусы review/partial не являются ACCEPTED.
31 View и их local embedded menus — визуальный scope B, behavior А; returned18
помечены А. Frozen LegacyParityVisuals/CommandIcons blobs сохранены. Coordinator
state/ownership/whitelist, shared driver/supervisor, модели, handlers, bindings,
availability/visibility/lifecycle, SQL/DB workflow и configuration не менялись.
Нового поведения DIV нет; full-size cache default и отложенные web/runtime gates
сохранены. Исторические S04/F06/cold-read/production границы этим пакетом не закрыты.

[Exact exclusions](../integration-exclusions.csv):236 PNG paths = прежние172 +64
новых. Координатор исключает картинки из integration/main и сохраняет B-копию до
приёмки. Никаких screenshot containers создано не было; product assets не исключены.
Новые [review-links.csv](review-links.csv) pinned к2192fce; доступность подтверждается
publication receipt. [validation.json](validation.json) содержит машинный итог и ограничения.
