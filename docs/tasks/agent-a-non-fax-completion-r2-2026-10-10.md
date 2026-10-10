# A-NONFAX-COMPLETE-R2 — завершить логику и реальное подключение

**ACTIVE revision37**, только **codex/agent-a-logic-completion-2026-10-10**. Начальная база d1650e07f226a91bc30b5133794e8387b7d4039b, твой product61934475; новый docs commit source не меняет. MERGE-ONLY-09 отменён, integration product не импортировать. [Общий план](non-fax-completion-r2-plan-2026-10-10.md), [exact ownership37](non-fax-completion-r2-ownership-2026-10-10.json) обязательны.

Задача пользователя: закончить недоделанное в своей ветке и исправить найденное review. Поэтому прежние P1/P2 остаются **задачами реализации**, не просто разделом Remaining в новом отчёте. Твои бывшие7неприменённых patches теперь можно и нужно довести до работающих сценариев самому.

## А1 — применить и закончить меню/контракты/композицию

Прочитать docs/handoffs/non-fax-logic-09/{api-and-boundaries.md,patch-pins.json} и все7patches. MainWindow.cs всегда твой; дополнительно тебе переданы MainWindow.Layout.cs, DocumentEditorSurface.cs/.Menus.cs, DocumentEditorWindow.cs. Остальные runtime composition partials уже твои. Их исходные blobs совпадают с B, конфликт импортов не требуется.

Адаптировать, применить и собрать **весь связный набор**, а не ограничиться git apply --check:
- Help menu и F1 → действительный NativeHelp/owned browser, отдельный HelpURL/code1 и независимость от ShowNews. Сохранять unavailable origin/URL guard; endpoint не выдумывать.
- ScannerAdd menu → captured origin/document, свежие права и actual scanner view; conditional capability/CanExecute, duplicate open и parent close.
- ResetColumns menu → все non-fax saved profiles, остальные preferences/fax styles сохранять, unreadable/corrupt/closed refusal.
- ZoomSelection → exact current page/revision/rectangle и window-local scroll/scale.
- SaveFragment → exact metadata до первого await, native selection delegate во **всех** main/embedded/child constructors, cancellation/close join; stale/reordered/removed selection не подменять.
- Existing captions/UIA/default keyboard semantics сохранить. New menu registration и KnownMainMenuCaptions/Mark — твои; UiTextCatalog translations уБ. Точные RU keys передать в own handoff, не менять B catalog. Уже известные keys перечислены и Б.

Проверить кликами/клавишами **actual registered production UI**, не прямым вызовом internal handler. Раздельно main и child/embedded paths; recording ports вместо реальных записей/печати. Source-created fake menu не доказательство готовности. Старые7patches отметить IMPLEMENTED с commit/tests, не сдавать снова как unapplied.

## А2 — P1 native SavePart/retained remainder

Завершить native владение retained remainder после выделения страниц: source graph/stable order/crop/rotation/layers, original revision/actor/intent, child chooser/lifetime, source ownership после первого commit, review/explicit follow-up, restart recovery и bounded cleanup.

Изучить существующие DocumentSaveRemainders/stand owner и native preparation/journal. Переиспользовать существующие contracts, добавить native composition вместо второй очереди/несвязанного journal. Refusal/failed/cancel before commit не теряет source/draft; successful first save не повторяется при остатке или optional failure; Unknown/open fence не даёт retry. Retained artifacts имеют конкретного owner до явного решения и после restart; close не оставляет orphan и не удаляет retained source раньше времени.

**ADR0007 source-remainder overwrite остаётся disabled.** Завершить независимую retention/review/restart/cleanup часть и доступное действие с остатком по исходному контракту. Не объявлять весь SavePart готовым, если именно финальная replace операция требует решения. В таблице разделить implemented retention vs overwrite decision; это не причина оставить весь native owner отсутствующим. Не включать command, который молча теряет остаток или ведёт в заведомый безусловный CapabilityUnavailable. Если нужный целый user flow невозможен до решения — дать exact границу и сохранённый доступный результат, не подменять его новым бизнес-workflow.

Существующие B-owned chooser/remainder views использовать через сохранённые public contracts. При необходимости самостоятельной новой functional view для этого пакета она разрешена в твоём ownership, с обычным compact legacy visual, без редактирования чужого файла. Добавлять view лишь если existing contracts действительно недостаточны.

## А3 — P2 SaveSelectedAsStamp: реальная административная операция

По legacy StampEditDialog/AddStamp/оригинальным image/rights/rules выяснить и реализовать typed maintenance workflow выделенного crop→BMP/изображение→catalog create/update. Это не размещение готового штампа, не подписание и не Download. До вызова capture точного source/page/revision/rectangle; свежие original permissions, selected image identity, required metadata/формат, bounded pixels/worker.

Сохранить исходные DB write targets/procedure order/частичные outcomes; не добавлять schema/columns/grants или новый серверный workflow. При неопределённом результате запись не повторять автоматически. Не использовать real production stamp для проверки. Controlled recording adapters + необходимая actual owned administrative view/command, explicit cancel/failure/stale/revoked/partial cases. Новые необходимые functional view файлы принадлежат тебе; existing B-owned StampChoice/Signatures UI не переписывать. Если original внешняя dependency реально отсутствует, указать exact source/symbol и выполнить всю независимую логику, не ограничиться «контракт не изучен».

## А4 — P2 imageless ScanCurrentDocument

Расширить native acquisition target: valid document/property/content identity без выдуманного image ID. Fresh actor/rights/signature checks и original NewImage write в существующий document. Existing image-backed target и NewDocument scanner path сохранить.

Захватить document/origin до открытия/await; смена shell selection не изменяет target; init/scan/save cancellation, detached/late callback, revoked/signed/deleted target и optional follow-up проверять с recording ports. NativeScannerDesktop/factories/consumer/Core у тебя, существующий ScannerWindow уБ и его constructor/API сохраняются. Физический scanner/device недоступен — code flow и controlled actual window закончить, device acceptance отдельно. Исправить related admission чтобы menu не обещал неподдерживаемый path.

## А5 — находки review в своей области

**H02 editor-main Escape:** DocumentEditorWindow.cs и editor surfaces теперь твои. Проследить настоящий обработчик. Открытый собственный Combo/DatePicker/context popup сначала получает Escape; окно/dirty draft не закрываются. Второй Escape без popup сохраняет исходную семантику. Обработчик не должен терять command routing или посылать input чужому окну. Остальные H02 dialogs Б исправляет самостоятельно, не менять их. No broad global hook.

**H04 demo-root lifecycle seam:** DocumentSaveStandWindow.cs передан тебе вместе с уже твоим desktop. Добавить безопасный invocation-owned fixture/root/read-only construction seam без fixed shared SaveGui roots/auto mutations при простом открытии. Non-fax mode не должен compose/run fax workflow; normal defaults сохранить. Это разрешённая минимальная изоляция препятствия от fax composition, не работа над факсами. Проверить actual root на private fixture + no foreign writes/cleanup. Показать нормальный/minsize view и дать Б воспроизводимый exact invocation handoff; сам код/проверку seam завершить в этой ветке.

Просмотреть весь свой183-row closure ledger и закрыть иной доступный non-fax IMPLEMENTATION_OPEN, который не перечислен выше. Не повторять уже исправленные capture/journal/preference работы ради отчёта. Новые реальные bugs в своей области исправлять адресно.

## А6 — проверка и итог

Сначала связная реализация, затем affected tests/actual routes по риску; имеющиеся regressions можно выполнять в процессе. Регрессии current revision capture/AbortIssue/Unknown/source ownership должны сохраняться. Одна общая сборка твоего конечного product для новых proofs, actual loaded hashes. No full suite/benchmark/fax suite/merge09 validation/new publish. Existing UIA focus/window-ancestor runner использовать, не возвращать исправленные harness ошибки.

Выдать:
- docs/audits/agent-a-non-fax-completion-r2-2026-10-10/report.md и report.json: exact final product/tree, changed paths, результаты actual menu/child/close paths, tests/hash/first failures/own cleanup, open defects;
- docs/features/non-fax-completion-r2/closure-ledger.csv: каждый прежний P1/P2 и183-row остаток→fix/evidence либо точный gate; H02/H04 отдельно;
- docs/handoffs/non-fax-logic-09/r2-caption-and-view-contracts.md с exact keys/additive contracts для Б; никаких неприменённых собственных7patches вместо результата;
- предложение обновления общих реестров, без canonical task/state/CSV/DIV правок.

Факсы не трогать, кроме доказанного препятствия non-fax с минимальной correction по общему плану. NativeElectronicFormPrintDesktop.cs теперь Б: H01/style/popup fix делает он, файл read-only для тебя. Ordinary push только своей A ветки, затем handoff и остановка. Никакого merge/integration push/новой merge-проверки.
