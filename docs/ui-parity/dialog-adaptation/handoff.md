# B-UI-05 — адаптация готовых диалогов, handoff

Реализован самостоятельный visual-only пакет для revision8: рассмотрены все30
назначенные формы, изменены22, остальные8 сохранены с поимённым обоснованием в
[assessment.csv](assessment.csv). Код и detached-проверки готовы к review.
**Native GUI остаётся BLOCKED**, поэтому полного runtime acceptance здесь нет.

Задание: `f8e9c72a92640dd0077208f672416f72d3d27f7a`.
Основные правки: `ffb42b042f5276c443024f0d4a873b40b0acc42d`.
Финальный продукт с пиксельной прокруткой и переносом полного tooltip: `0407fa5f39f47eaf7d21ee50a175c48e2660e7f5`.
Финальная detached-проверка на tool/source `953b57ce73e78a34faf7c0eb2b790633cb041634`; native baseline tool `bdf8e5c986beec3dfbafa36133e9e3e0b66272cc`.
Неизменяемые24 PNG и JSON receipts: `fe5f3187cbb4981d44b54826b8852529fb072175`.
Baseline WPF — `651c11c597447a40b71d83008df420515fe89bf0`; пять DLL/apphost
fingerprints совпали с предыдущим visual receipt, snapshot сохранён до новой
сборки ([baseline verification](baseline-verification.json)).
Report SHA — commit, впервые добавивший этот handoff; точное значение и remote
verification фиксируются отдельным publication receipt после ordinary push.

## Что исправлено

- Catalog/Folder: длинные заголовки, объяснения и существующие status/error тексты
  ограничены компактным excerpt с полным текстом в tooltip. Они больше не должны
  забирать всю высоту списка и сдвигать нижние команды за клиентскую область.
  Подтверждения CatalogShare/FolderDelete получают прокручиваемый исходный prompt.
- DocumentTypePicker/TypeSelection: status занимает отдельную строку полной
  ширины, OK/Cancel остаются справа ниже. Длинное сообщение начинается с первой
  строки и не перекрывает команды. В редакторе правил минимальная ширина кнопок
  выбора —24DIP; исходная прокрутка девяти условий сохранена.
- FolderRules: имя правила переносится в пределах42DIP и сохраняет полный tooltip.
  SharedAccess получает tooltip уже разрешённого полного имени, без новых reads.
  Catalog/Folder/Search списки и autocomplete hints используют уже имеющийся
  полный caption в tooltip; DisplayMemberPath, IDs и row sources не заменены.
- SourceSearch: wrapped options/summary ограничены шириной viewport. Для строки,
  превышающей высоту viewport, добавлена **виртуализированная пиксельная прокрутка**:
  последняя строка доступна через ScrollToEnd. Существующие message/status, условия,
  footer, categories, default/cancel и command order сохранены.
- SearchDecision: полный prompt прокручивается, при XML review резервируется
  отдельная область details. SearchInterval/SearchStorage получают явный bounded
  excerpt/full tooltip существующего validation/status текста.

Все изменения перечислены по файлам в assessment. Новый helper
`Controls/CompletedDialogVisuals.cs` вызывается только из B-owned форм; implicit
styles, общие ресурсы, model callbacks и UI/DB behavior не добавлены. Handler
bodies, model bindings/availability, операции, XML, async/lifecycle не менялись.
Прокрутка и размеры здесь относятся к разрешённой визуальной адаптации.

## Проверка

Focused `dotnet format` и verify для изменённых Views/helper и private probe —PASS.
Финальная Release WPF build на `e3c2604` —PASS,0 warnings/errors. Schema/column/SQL
проверки не запускались; сборка referenced SchemaGuard assembly не является их запуском.

**124/124 существующих portable теста**,0 failed/skipped, девять целевых семейств:
[portable-tests.json](portable-tests.json). Прогон выполнен на `ffb42b0`; после него
изменены только WPF pixel-scroll helper и private rendering probe. Все проверенные
portable source files остались идентичны. Полный2141 suite не повторялся.

**12/12 финальных detached-layout сценариев** на продукте `e3c2604` и tool `bfc159f`.
При одинаковом synthetic long-data stress baseline показал geometric overflow
в шести формах; финальные commands/lists помещаются, bounded messages имеют full
tooltip, oversized summary реально прокручивается до последней строки. Сопоставлены
ID, caption, enabled/default/cancel и TabIndex всех commands — без расхождений.
Это проверка существующей компоновки, не новых функциональных состояний.

[12 пары](comparison.csv) и [24 pinned изображения](review-links.csv) просмотрены
как исходные PNG и скопированы побайтно. Изображения — **SIMULATED_LAYOUT**:
реальные Views с синтетическими public ports, detached Measure/Arrange/dispatcher
layout, без Window.Show, native popup или ввода. Текстовый stress и одна rule row
инжектируются только в presentation; controller private state не подменяется.
Setup rule применения создаётся через in-memory simulator, без SQL; View mutation
counter остаётся0. Каждый compiler/probe имеет внешний deadline180/90s, actual exit
и свежую проверку отсутствия своей точной CIM identity. Это не reusable-stand proof.

Raster trials100/125/150/200 используют **одинаковую DIP-компоновку**. Экспортирован
только100% raster;125/150/200 не доказывают native layout rounding, resources,
chrome/placement или реальные popup bounds. Old31-state GUI matrix не повторялась.

Первый reflection failure и первый after-layout failure сохранены в
[first-failures.json](first-failures.json), исходные private artifacts не удалены.
Для первого исправлен выбор declared Render signature. Для второго исправлен
реальный minimum width chooser18.22→24DIP, assertions не ослаблены. Дополнительно
исправлен сам renderer: opaque фон, deferred star columns, arranged root offsets.
Промежуточные диагностические rasters не заменяют финальный pinned evidence.

## Native gate и оставшиеся отличия

[Capabilities](capabilities.json): доступный monitor scale100%;125/150/200 native
режимов при проверке нет. Системные DPI/OS/ACL не менялись. Найдены два executable
кандидата legacy и .NET2 runtime file; запуска и сопоставления runtime не было.
Ориентир сохраняется **SOURCE_REFERENCE_ONLY**, а не отсутствие файлов runtime.

Первоначальный [inventory denial](initial-stand-check.json) сохранён. После завершения
своих probes выполнен настоящий **post-acquire preflight** общего
`Global\DocView.AgentAB.StandLease`: acquire New успешен, inventory unreadable,
GUI не запущен, mutex возвращён, Success=false
([final proof](final-stand-preflight.json)). Mutex return не объявлен runtime PASS.
Чужие процессы, права, общий supervisor/driver не менялись.

Остаются: native changed-state GUI/focus/scroll/hover после readable stand preflight;
длинные реальные captions в detached dropdown/hints/context menus; native higher-DPI
и matched legacy runtime. Геометрия ToolTip, chrome и monitor placement не доказана
detached renders. Fixed source Canvas forms сохраняют свой размер/основные области;
новая resize/lifecycle модель не вводилась. FolderMove по-прежнему approved accessible
replacement. Оригинальные уже принятые DIV/security/accessibility ограничения сохранены.

## Границы и доставка

SearchDocumentPicker передан А и не изменён; BUI04-A-CLOSE-01 остаётся его задачей.
Core/Application/Infrastructure/SQL/projects, A tools, ownership/tasks/state,
LegacyParityVisuals/CommandIcons и прежние evidence сохранены. Inventory139 IDs
сохранён. [Exact exclusions](../integration-exclusions.csv): **272 PNG paths**,
исторические236 побайтно/по записи сохранены и добавлены24 simulated и12 native baseline PNG. Весь новый
embedded evidence bundle исключается из integration/main; product assets остаются.

Ordinary push только `codex/agent-b-legacy-ui`, без force/other refs. Сводка и SHA —
[validation.json](validation.json); публикация — publication.json после push.
После доставки — ожидание review и опрос своей ветки раз в15 минут. Новый коммит
с заданием нужно читать и брать в работу, не останавливаться на его обнаружении.

## Финальное состояние при доставке 07.10.2026

Финальный Release binary и detached receipt относятся к продукту `0407fa5`,
а не к промежуточному `e3c2604`: 12/12 layout PASS, wrapped tooltip prototypes
проверены; [source attribution](final-source-attribution.json) сохраняет точные hashes.
Стандартный строковый tooltip в native промежуточном запуске растягивался до1920px.
В финальном helper полный caption переносится в560DIP и прокручивается в пределах400DIP;
обычные hover delay/duration сохранены. Native-приёмки этого исправления пока нет.

Успешный native **baseline**:12/12 при96DPI, actual exit и readable reusable stand,
commit `cde7ed28a9b297b6efca354aa452aecd54dff6da`,
[native review links](native-baseline-review-links.csv). Это historical before proof,
не final-product PASS. FolderRules native list пуст; filled long-cell stress остаётся
только simulated. Частичные after captures не приняты и не подменяют final evidence.

Повторная read-only проверка inventory в08:48:52 UTC: RUNNER_COMMAND_LINE_UNREADABLE,
PID14080. GUI/SQL не запускались; неизменный fail-closed blocker не обходился,
чужие процессы не завершались. Сохранён [delivery inventory](delivery-inventory.json).
Реализация и доступные проверки завершены; финальная native acceptance **BLOCKED**.

При доставке проверены все272 уникальных PNG paths и SHA256:0 mismatches;
JSON reports читаются, diff whitespace check проходит. Новые product edits и повторные
успешные сборки/тесты для этих docs-only изменений не выполнялись.
Независимый untracked `experiments/` в доставку не включён.