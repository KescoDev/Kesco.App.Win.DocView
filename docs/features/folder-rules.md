# B05.03 — правила рабочих папок

Реализация нового клиента завершена на локальном стенде 02.10.2026. Это не
подтверждение production parity. Источники, поля и предварительный аудит:
[задание](folder-rules-assignment.md); решения — DIV-057–059 в
[едином регистре](../legacy-divergences.md).

## Пользовательский контракт

Из контекстного меню непустого узла Work или меню настроек открывается список
правил выбранной папки. Список постраничный, по 100 записей. Доступ владельца и
текущего заместителя проверяется сервером; создание самих папок остаётся только
у владельца. Правила общих папок не выдаются через право замещения.

Создание и редактирование сохраняют название, режим отправки/получения, девять
типизированных условий и два флага расширения типа. Непустые условия обязательны.
Название обрезается по краям; исходный текст сообщения сохраняется без нормализации.
Для исходных varchar(300) проверяется представимость без потери или усечения.
Отмена редактора не пишет данные. Сохранение **не применяет** правило к документам.
Изменение режима отключает противоположное условие участника; незавершённые значения
остальных строк сохраняются в detached draft.

Уникальность названия и набора условий проверяется без собственного ID. Полный
исходный snapshot, включая audit, сравнивается read-only перед исходной отдельной
командой; между проверкой и записью возможны concurrent изменения, атомарного CAS нет.
No-op не обновляет audit; stale/conflict/denied не закрывает редактор как успешный.
Удаление выполняется отдельными исходными ID-only командами по порядку выбора.
Полная предварительная проверка отклоняет уже устаревший набор до первой команды;
поздняя ошибка может оставить подтверждённый префикс удалений. Независимые finite
receipts переживают позднюю отмену; unknown outcome сохраняет draft/list и блокирует
запись до explicit refresh, без retry или fake rollback.
Все13definition fields соответствуют активному Business FolderRule.SaveRule;
audit/destination edit не присваиваются. Дополнительный SCOPE_IDENTITY read даёт
лишь candidate ID для отдельной post-trigger проверки, не source output/success.
[Исходные границы CRUD](folder-rule-crud-pattern-restoration.md).
Удаление правила не удаляет уже распределённые документы.

После уточнения пользователя05.10.2026 native ручное применение восстановлено
к original sp_ПрименитьПравилоПапкиДокументов: rule Int, optional source Int
omitted для root, include-subfolders Bit. Нет outer client transaction/own
membership DML. Preflight проверяет известный stale/denied перед RPC, но не
обещает atomic CAS до commit. Native preview читает original matching и scope,
root/subtree может затрагивать другие authorized workspaces; предупреждение
видно до Apply. Из обычной папки исходная запись остаётся. Архив не удаляется.

Original procedure не возвращает exact transitions/counts. Normal completion
имеет explicit AppliedWithoutTransitionReceipt: refresh рабочего списка, без
фиктивной нулевой receipt или guessed undo. Simulator по-прежнему возвращает
exact atomic transitions и whole-action history; его поведение не является
native server evidence. Preview ограничен100 samples/1000 distinct matches;
capacity отказ происходит до dispatch, но не обещает ограничения race между
preview и original RPC. [Source-based исправление](folder-rule-apply-pattern-restoration.md).

## Matching и автоматическая маршрутизация

Направление, дополнительные sender/recipient и текст проверяются независимыми
EXISTS, как в ручной legacy процедуре. Они могут относиться к разным сообщениям.
Подписавший — effective substitute/author; служебный тип 101 исключается.
Тип включает anchor, выбранные descendants и synonyms под unnamed parent.
Native preview сохраняет original directed closure/IGNORE_DUP_KEY и известный
дефект negative predicate, поскольку Apply authority остаётся original server
procedure. Исправленный complement и efficient frontier в Domain/simulator
сохраняются отдельно; они не объявляются исправлением серверной процедуры.
Решения DIV-057/059 пересмотрены в едином регистре согласно последнему указанию.

SQL использует существующий Inventory.fn_ReplaceKeySymbols: поисковая копия
заменяет tab/LF/CR/NBSP и экранирует LIKE [, _, %. Это уже буквальное contains;
исходный текст не переписывается. Simulator использует OrdinalIgnoreCase как
приближение SQL collation; полного равенства правил сортировки не заявлено.

Существующие sp_ДоставкаСообщений и sp_ОтправкаСообщения читают физическую таблицу
правил. Их DDL/логика не изменены. Simulator отдельно воспроизводит received
routing текущего сообщения и sent routing, которое в legacy игнорирует текст.
Automatic negative-anchor semantics сохраняются отдельно от исправленного manual
matcher. Настоящая серверная доставка и её конкуренция остаются B06/B20.

## Слои, асинхронность и владение

- Domain: FolderRuleDefinition/Snapshot, ограничения и чистый FolderRuleMatcher.
- Application: три порта и FolderRuleService, 30-секундный deadline, отмена,
  проверка receipt, безопасный correlation/outcome/duration log. Caller владеет Task.
- SQL provider: SqlFolderRuleStore и allowlisted SQL через отдельную DataAccess
  сборку; исходные authorized views, write guards, range locks и triggers.
  Полный CAS кодирует текст исходного snapshot как UTF-16LE base64 в XML-параметре:
  XML-нормализация CRLF не должна превращать unchanged edit в stale. Это транспорт
  параметра, не новый DB XML storage. SQL использует синтаксис SQL2008R2, runtime
  проверен только на SQL Server 2022.
- Simulation: immutable publication под общим folder lock; fault/cancellation
  до commit; отдельное пространство заместителя и явный отзыв доступа.
- Presentation.Core: FolderRulesViewModel, одна bounded очередь ёмкостью 1,
  detached editor, captured preview и общая WorkHistory. Повторное действие
  разделяет активную Task; dispose отменяет и дренирует consumer.
- WPF: owned modeless list/editor/apply windows, C# visual tree и виртуализация.
  MainWindow при закрытии отменяет дочерние операции и ждёт owned cleanup.

Подтверждённый receipt не теряется из-за поздней отмены. Неопределённый write
outcome не повторяется автоматически: требуется явное успешное перечитывание.
История записывается до отменяемого refresh после подтверждённого apply.
Логи не содержат SQL, исходные условия, персональные значения или credentials.

## Компоновка и проверка

Ориентир — PropertiesFolderRuleViewDialog/SearchDialog/ApplyDialog. Сохранены
последовательность список → редактор/выбор области, имя сверху, направление,
условия с checkbox и lookup, флаги типа, нижние действия. Современные replacements:
virtualized DataGrid вместо legacy грида; typed inline draft вместо набора
синхронных condition dialogs; virtualized список иерархических путей вместо
legacy TreeView области. Они сохраняют выбор одной папки и подпапок, снижают
связность/время создания визуала. Точная пиксельная идентичность сейчас не требуется.
Modern screenshots осмотрены; численный процент сходства не измерялся.

FolderRuleTests, FolderRuleCoordinationTests и FolderRuleSqlStandTests содержат
27 проверок: валидация, CRLF/raw text, encoding, own-ID/stale/atomic delete,
directed cycles/negative predicates, независимые сообщения, типы/подписанты/лица,
root move/non-root copy/subtree/equal captions, no-op/whole history, timeout,
cancellation/late receipt, uncertain write, queue drain и substitution isolation.
SQL fixtures — rollback-only DML с исходными triggers. FaultExecutor проверяет
rollback между добавлением назначения и удалением root внутри savepoint fixture;
это не эмуляция потери подтверждения настоящего сетевого COMMIT.
Отзыв замещения в fixture выполнен откатом grant к savepoint, не запрещённым
переизменением даты назначения; настоящий переход expiry ещё не проверен.

tools/Test-DocViewFolderRules.ps1 запускается независимым supervisor с общим
deadline 300 секунд и step deadline 35 секунд. Завершённый сценарий: **10 PASS**,
нет неожиданных окон; CRUD, cancel, preview/invalidation, apply, delete-rule-only,
whole-action undo, закрытие owner с редактором и фактический owned process exit.
Проверена семантическая UI Automation; native mouse/keyboard ввод этим прогоном
не подтверждён. Медленная отмена apply проверена controller tests, не зависшим
GUI сервером. Скриншоты/логи в TEMP, в Git не включены.

Общий Release прогон с DOCVIEW_TEST_SQL=1: **1112 passed, 0 failed, 0 skipped**,
2 мин 24 сек. Последняя Release сборка — 0 warnings/errors. Проверка согласованности
плана — 21 область/21 подробное задание/41 сценарий, 23 StandVerified; это проверка
документов и путей исходников, не проверка DB schema/columns и не build hook.

Остаются production rights/automatic delivery, SQL2008R2 runtime, конкуренция
со старым клиентом, реальный common employee/expiry, нагрузочные границы и
сопоставление legacy runtime screenshots/high-DPI в B19/B20. Следующий сценарий
— B05.04 общих папок с отдельным заданием и серверной матрицей прав.

Current original CRUD restoration:73 selected tests PASS/0SKIP20s, including real SQL thirteen-field writes/nullable/raw text/source-order deletes, stale/full selection, actual rights revocation, lost responses/receipt failures/invalid identity/verified prefixes/late cancellation and portable quarantine; original triggers active, external rollback only. Focused format/verify and full Release0warnings/errors4.29s passed, plan21areas/42scenarios consistent. Current GUI foreground gate and production/SQL2008R2 acceptance pending. Whole B13 logic/test phase remains unfinished.