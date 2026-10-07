# A-DEV-05 — desktop composition/display handoff

07.10.2026. Доступный объём [задания](../tasks/agent-a-desktop-completion-8h.md)
реализован и проверен; передан на review, **не объявлен production/visual acceptance**.
[Предварительный анализ и порядок](../features/agent-a-workspace-composition-assignment.md)
выполнены до изменения поведения. Работа только в `codex/agent-a-development`.

## Снимки и границы доказательств

| Назначение | Точный commit / результат |
| --- | --- |
| Анализ legacy и DIV до реализации | `ab1abc074c2a0ff5ffc981cc765257e54fd3e9bb` |
| W01/W02/W03: владельцы toolbar, страницы и верхняя область | `83a4bfa8b5546c048bcec76d245c5ae912ba2dec` |
| W04/W05/M01: display facts и локальные карточки | `0537ec5d647fcf2b95b82360d28251522a28ad6b` |
| Новые тесты и первый GUI runner | `1697c476f54f10eaad58d33e93b193a90c1435fd` |
| Финальный implementation/test/tool candidate | `8cfbfd1f6bbaac9e0b7e4b2d4552b4b755ac7c5a` |
| Финальные26 новых тестов | Сборка и supervisor SourceSha `8cfbfd1`;26/26 PASS,0 FAIL/NOT EXECUTED, normal native exit0 |
| GUI product source | Release WPF построен после `0537ec5`; между ним и `8cfbfd1` **нет diff в src/**. GUI использует этот продукт, не будущий report commit |

Report SHA определяется commit, содержащим этот файл (`git log -1 --format=%H -- docs/audits/agent-a-desktop-completion-handoff.md`);
его нельзя подставлять вместо tested source. Последующие docs-only правки не
требуют повторять runtime. [A-DEV-04 handoff](agent-a-image-workflow-handoff.md)
сохранён: full2169/2169 SQL/save opt-in и четыре connected image GUI относятся
к его tested785f8e8, **не являются full suite текущего8cfbfd1**. По условию05
для чистого presentation diff вместо нового full использованы затронутые проверки.
B13 остаётся InProgress; native/master/B14/browser gates этим не открыты.

## Реализованное поведение

- W01/W02: каждая поверхность создаёт собственную command band для своего
  preview. Main/child размещают её в общей верхней панели; один WPF control
  не перемещается между окнами. Сохранены First/Previous/Go/Next/Last,
  rotate/zoom/thumbnails/edit/stamp/copy и их прежние predicates. Editable
  page combo использует ленивый индексируемый readonly список, Enter/выбор
  вызывают существующий Go. Ctrl+N/Ctrl+B и PageDown/PageUp маршрутизируются
  только из viewer/его toolbar; текст, grid/messages и inline editor сохраняют
  свой ввод. GUI подтвердил Ctrl-маршруты и dropdown; физические PageUp/PageDown
  общий driver не поддерживает и отдельно не отправлял.
- W03: варианты слева, lazy signatures справа в верхней секции, конечный
  height budget и прокрутка. Сохранены переданные B рамки/типографика,
  authorization/capability и отмена. В минимальном child600×400 изображение
  остаётся полезным, readonly Reload подписи реально доступен через scroll.
- W04: полный sender/time/recipients/body остаётся readonly/selectable;
  при узком размещении пары становятся последовательными строками. Сохранены
  paging/recycling/pixel scrolling и minima160/80/64. Длинное сообщение создано
  обычным demo composer, проверено целиком и прокручено в каждом из3 размещений.
  Отдельное произвольно длинное имя сотрудника в SQL не добавлялось; стендовые
  имена и полный body проверены, extreme-name/matched-runtime parity остаётся
  отдельной проверкой.
- W05: Core вычисляет точный InfoStyle tone из уже доступных actor, текущего
  image SavedAt, read mark и существующего whole-hour display basis. Старое/
  равное — Older; новые own/other read/unread различаются. WPF только переводит
  tone в brush, оставляя читаемую selection/high-contrast palette. Строки
  сохраняют identity при изменении цвета. Неподтверждённые actor/image/sender/
  clock/context дают neutral per DIV-139, без дополнительного SQL или mark write.
- M01: свойства отображают исходные UTC audit fields локально строго
  `dd.MM.yyyy HH:mm:ss`; null/MinValue явно unavailable. Значения Original,
  draft и revision predicates не меняются. Creator/editor открывают captured
  readonly локальную карточку из уже загруженных ID/name/role/date. Профиль/
  контакты явно недоступны per DIV-138; URL/browser/new directory read отсутствуют.
  Карточка входит в общую command cancellation/disposal и ждёт actual Closed.

Legacy readonly cda8bc4 и точные source anchors приведены в предварительном
анализе. Сохранены maximized25/75, manual viewport intent и обычная command
семантика. No DataAccess/Persistence/Application/Domain change в этом пакете;
no server-visible read/write pattern, schema, audit assignment или native write.
Main-window stand save/delete не активированы, cache default не менялся.

## Проверки и первые сбои

Release WPF —0 warnings/errors; финальная сборка test artifacts —0 warnings/errors,
25.33s. Focused format/verify Core/WPF/new tests и PS UTF8-BOM/parser/diff checks PASS.

| Проверка | Фактический результат |
| --- | --- |
| Первый focused run |75/75 PASS,0 FAIL/NOT EXECUTED, native exit0,26.93s:19 workspace +7 audit новых instances и49 существующих message/content/preview/action |
| Дополнительные architecture/MVVM/owner regressions |28/28 PASS,0 FAIL/NOT EXECUTED, native exit0,3.77s |
| Финальный source-pinned new26 |26/26 PASS, native exit0,26.73s; повтор только новых тестов после финальной сборки для точной привязки artifacts к8cfbfd1 |
| Demo GUI4 | PASS; два normal root exits0, child actual Closed; последний checkpoint normal exit132.5s; simulator не запускает native decoder |
| SQL GUI5 | PASS; actual root0 и наблюдаемый decoder0; последний exit checkpoint57.5s; existing guard и document row equality |
| Narrow SQL child GUI7 | PASS; upper/lazy/minimum/scroll-to-Reload/independent-page/close; actual root0 и decoder0; exit checkpoint23.1s, metadata unchanged |

Это23.1/57.5/132.5s **времена checkpoint**, не выдуманный общий supervisor timing.
GUI6 также прошёл child geometry/close; GUI7 добавил проверку доступности Reload
через scroll и заменяет только это недостающее утверждение. Не повторялась старая
полная матрица GUI или полный test suite ради отчёта.

Первые failures сохранены отдельно и не затёрты:

1. Build CS0104: WPF и UI Automation Condition; исправлен явным WPF alias.
2. GUI1: FindFirst в main UIA tree выбрал status owned child. Screenshot main
   действительно page3, child page2. Исправлен runner nearest named Window HWND;
   это не дефект product page isolation.
3. GUI2: anonymous WPF menu popup тоже Window. Runner сохраняет named host
   boundary, пропуская anonymous popup, но исключая другие named owned windows.
4. GUI3: fixture оставляла trailing space, existing MessageSend.Normalize.Trim
   законно убирал его. Fixture теперь trim до ввода; assertion полного body остаётся
   точным. Product normalize не менялся.
5. GUI4 SQL: первая page25s-проверка завершилась во время existing CPU fallback.
   Typed logs подтверждают transport failure/retry, thumbnail resource busy;
   **первичная причина cold/transport не доказана, остаётся OPEN**. Existing worker
   допускает два20s read-only attempts и teardown; runner теперь наблюдает весь
   контракт50s с independent step65s. Нет изменения renderer/default/backend или
   product deadlines. GUI5 прошёл без такого сбоя; это не его исправление и не
   закрытие S04/F06/исторического cold-read.

Исполнитель просмотрел PNG main/child tools, длинного текста/минимума, real upper
signatures, properties dates и child minimum. Это не matched legacy/higher-DPI
acceptance. GPU/SQL2008R2/production external profiles и native integrations
не проверены заново и не объявлены доступными.

## Владение, готовые Views и сдача

Revision5:31 B-reserved Views + LegacyParityVisuals + CommandIcons =33 frozen
blobs неизменны. Нет edits B tools/shared supervisor/coordinator START/state.
Unrelated untracked root `DocumentEditingHostService.cs` оставлен untouched.
Нет импортов B, force/reset/rebase/tags/submodule split. GUI/SQL intervals
держали `Global\DocView.AgentAB.StandLease`, finally release; независимый atomic
acquire после GUI успешен, собственных app/decoder/testhost процессов не осталось.
SQL cases SELECT only, без fixture reseed/rights overrides; synthetic send Demo
затрагивает только память своего процесса.

Ниже точные A-owned candidate blobs; inventory не расширяет whitelist B.
Prefix paths: `src/DocView.Presentation.Wpf/`.

| View/support path | Blob |
| --- | --- |
| MainWindow/MainWindow.cs | `626ec8d0948aeb8a527a9433ba35a593c7885162` |
| MainWindow/MainWindow.Layout.cs | `349cccf8e3334b57757a162638c3a22ad6e7488e` |
| MainWindow/MainWindow.Documents.cs | `835975f31fc8e7d7d0d9560a59aa226b55a65050` |
| DocumentWindow/DocumentWindow.cs | `cf0dd1eb9d6814e51d1c25c552cab0815f0219f4` |
| Content/DocumentContentSurface.cs | `944aea74dd17787f74c1e0851d1cd6b44e5f1877` |
| Content/DocumentContentSurface.Navigation.cs | `65be7a9c933d760b79c46f7720e6b7e691a5509f` |
| Messages/MessagePane.cs | `41cfe499312eda4b1050c35f35486d7fbde39a8a` |
| Signatures/DocumentSignaturesPane.cs | `7c4305b93ebe9d6200c25202f0d23475e6bf942e` |
| DocumentProperties/DocumentPropertiesWindow.cs | `e9f8879f950aa995ba429c9da95c1cea645fa437` |
| DocumentProperties/DocumentPropertyInteractions.cs | `3f7ba7dc26968ed9714853848194fc659ca5c329` |
| DocumentProperties/DocumentPropertyAuditWindow.cs | `57968f8b2cce56d90ff12cf6ee08f1661bcae963` |

[Ready forms inventory](../ui-handoff/agent-a-ready-forms.md) описывает законченные
состояния. Raw TRX/PNG/logs/manifests/first-failure/release evidence остаются private:
`%TEMP%\docview-workspace-composition-evidence-path.txt` указывает корень; они не Git.
Публикация — обычный push только своей ветки с проверкой remote HEAD. По последней
команде пользователя после публикации отчёта опрашивать свою ветку **раз в15 минут
только в ожидании**, не во время исполнения. Новое задание/review — решение координатора.

## Ответ на A05-R1 / A05-E1 — 07.10.2026

По [follow-up](../tasks/agent-a-desktop-review-followup.md) исправлен только
собственный validation scope `tools/validation/workspace-composition/`.
Исходники продукта, проекты, DB, frozen Views/Б, shared supervisor, ACL и
координационные документы не менялись. Guard/tool/test source:
**`b4769f14a40fee947a9c0012ac9d2c22a9398feb`**; отчёт/evidence публикуются отдельным
commit, без вымышленного собственного SHA в тексте.

После каждого normal/new/abandoned acquire проверяется свежий inventory до
GUI/SQL. Survivors, неидентифицируемый relevant runner или недоступный inventory
дают отказ. После каждого case: положительные конечные worker exit observations,
отсутствие точных owned PID/start-time/executable instances и новый пустой stand
inventory до следующего case и release-success. Декодеры регистрируются также
в ходе ожиданий; Demo reopen сохраняет identities/exit observations обоих roots.
False `WaitForExit(5000)`, неизвестный identity или отсутствующий receipt не
считаются успехом. Первый сценарный failure не заменяется cleanup/receipt failure.
Возврат kernel mutex в finally отдельный от `StandReleaseSuccess`: новый запуск
обязательно повторяет preflight, поэтому отказ не стирает surviving blocker.
Чужие процессы guard не завершает.

Проверены parser/UTF8-BOM трёх PS scripts и `git diff --check`.
**17/17 focused regression PASS, actual PowerShell exit0, 0.3594439s** на указанном
SHA: busy, обычный/abandoned survivor, обычный retry после отказа, failure cleanup
с невыходящим собственным child, false конечный wait, неизвестный identity,
postflight survivor, недоступный inventory, release/receipt failure, чистое
успешное освобождение. Это actual changed guard functions с isolated ports и
process doubles, без общего mutex, GUI, SQL, настоящего зависания/kill.
Новый runtime GUI/full suite/build продукта не запускался по границам задания.

Прежнее утверждение о finally release/independent acquire в разделе выше —
историческое наблюдение. Оно **не доказывает** безопасное освобождение старым
wrapper после всех cases; R1 не переаттестует исторические GUI-прогоны. Реальные
наблюдённые normal root/decoder exit0 сохраняются отдельным фактом.

По явному разрешению E1 доступны [материалы review](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/a0dc45fb5bd3745b615ab24d25960925e564a810/docs/audits/agent-a-desktop-evidence/README.md):
12 вручную просмотренных неизменённых synthetic PNG А, [manifest](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/a0dc45fb5bd3745b615ab24d25960925e564a810/docs/audits/agent-a-desktop-evidence/manifest.json),
санитизированные результаты full2169/focused75/owners28/repeated26 и семи GUI,
SHA/hashes, наблюдённые exits, первая ошибка/оговорки и два собственных A03 before.
Всё в evidence directory **REVIEW-ONLY, EXCLUDE FROM FUTURE INTEGRATION/MAIN**;
сырые каталоги/SQL/credentials/логи и PNG Б не публикуются. Handoff04 и первичные
TEMP failures сохранены без изменений. Повторные 26 не считаются ещё26 уникальными.

При доставке обнаружена несогласованность в прежнем Demo child PNG: combo2,
видимый footer3 после успешной UIA Page2 assertion. **OPEN_CAPTURE_INCONSISTENCY**:
причина не установлена, картинка используется только как composition evidence,
не подтверждение painted page-content parity; product fix не объявляется.
У SQL minimum child page1/изображение/footer согласованы. Для новых окон before
нет; legacy **SOURCE_REFERENCE_ONLY**; actual window/monitor DPI не записан.
Отдельные original-run binary/per-run tool fingerprints A04/A05 не захвачены:
это явный gap, текущие файлы не выданы за прежний build receipt.
Cold/transport, S04/F06, B13/native/browser/production gates остаются открытыми.

## A05-V1 — промежуточный результат, 07.10.2026

**НЕ ЗАВЕРШЕНО: новый GUI proof заблокирован окружением.**
[Компактный checkpoint](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/a0dc45fb5bd3745b615ab24d25960925e564a810/docs/audits/agent-a-desktop-evidence/a05-v1-checkpoint.json)
содержит исходный спорный материал, офлайн-проверку и фактический отказ lease guard.
Product/source не изменён: `src` побайтно совпадает по Git diff с
`0537ec5d647fcf2b95b82360d28251522a28ad6b`; tool/test
`cecd5558918c985c420023fc09cd8027f3360d1c` / `aad0da33a10f17afde36ee15a0298655e3ce9e17`. Это не новый функциональный этап.

При прямом повторном просмотре **того же** `a05-child-band.png` виден footer
«Страница 2 из 3», а не3. SHA256 остаётся
`8dd4d380cf6341989987579ca2d6e48557632c27e1555464fc62ecfe34d51603`.
Цифра текущей страницы в footer имеет рисунок2 (пиксельный прямоугольник
x67/y675/7×9 записан текстом в receipt). В основном изображении исходного PNG
44883 пикселя grid-маркера page2, ни одного маркера page1/page3 при выбранных
image-only границах. Источник маркера — неизменённый
`SimulatedContentRenderer.RenderAsync`: G=100/140/180 для страниц1/2/3.
Таким образом, прежнее утверждение handoff о видимом footer3 было ошибкой
транскрипции материала. Первое утверждение и исходный PNG сохранены; причина
не подменяется случайным новым PASS. Product navigation defect не доказан.

Добавлен один `DemoChildConsistency` case в собственный workspace wrapper:
main3, child1→Next2, одинаковые before/after capture факты combo/selected
thumbnail/footer/navigation-ready, независимый painted-page marker и точное
сравнение пикселей historical/current footer. UIA-строка сама по себе не даёт
PASS. Shared supervisor/driver, guard, deadlines, SQL, production source и31
View Б не менялись. `Test-PageConsistencyEvidence.ps1`: **3/3 PASS**, PS exit0,
0.5862957s, только офлайн-reader; это НЕ runtime child acceptance.
Provenance report SHA исправлен на полный
`4561fa2924a687cf18a797b13c26636cabc15b37`, bundle hash обновлён.

Фактический narrow запуск остановлен `StandPreflightSurvivors` **до worker и
DocView**. Mutex acquired/returned=true, casesStarted=0,
StandReleaseSuccess=false; actual own GUI exits отсутствуют, поскольку процессы
не запускались. Текущий Nick не elevated; ОС возвращает access-denied при
запросе владельца/command line трёх PowerShell PID16780/9052/9196. Чужие процессы
не закрывались, ACL/guard не ослаблены. Пользователю передан запрос перезапустить
Codex от администратора для определения назначений процессов.

Осталось: после изменения доступа fresh preflight, один подготовленный narrow
case, synchronized after PNG/hash/факты и сравнение footer с исходным PNG,
actual own exit/release proof, затем завершённый ответ V1 и review координатора.
Полная suite/старые GUI matrices/browser/native/production не запускались.
Evidence остаётся REVIEW-ONLY / EXCLUDE FROM INTEGRATION/MAIN. Опрос GitHub не
выполняется во время незавершённой задачи.
