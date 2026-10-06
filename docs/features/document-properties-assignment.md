# B11.01 — реквизиты, связи, подписи и защита

Текущее native исправление server-visible patterns05.10.2026:
[исходные раздельные записи реквизитов/лиц](document-properties-pattern-restoration.md).
Для подписи/штампа и финансовых операций выполнять также
[исходные раздельные команды](document-signature-pattern-restoration.md).
[Поиск похожих документов](document-similar-pattern-restoration.md) возвращает
original RPC для B11 и общий source mapper с B13.
Оно заменяет историческую atomic-store формулировку ниже; partial effects не
выдаются за rollback. Runtime proof исправления отслеживается отдельно от старой приёмки.

Обязательное дополнение [migration-agent-plan](../migration-agent-plan.md#16-b11--свойства-формы-связи-подписи-и-защита).
Baseline: `docView_old` cda8bc4; исходники CP1251 читать с явной encoding.
Статус 03.10.2026: B10 и B11 приняты на локальном стенде (StandVerified).
B11: Release build 0 warnings/errors, 1402 PASS / 0 FAIL / 0 SKIP, full GUI PASS.
Отчёт: [Document properties validation](document-properties-validation.md). Property a/b call path
и перечисленные SQL objects прочитаны; это не заявление полной проверки всех
веток EForm/бухгалтерии/подписей. Непроверенные ветки ниже остаются заданиями,
а не автоматически выбранными правилами. Исходная схема неизменна.
Domain/Application, SQL atomic store и portable properties ViewModel добавлены;
также добавлены signature service/SQL adapter, наблюдаемые post-commit follow-ups
и bounded SimilarDocs read с source predicates. Links Domain/Application/SQL и
property/own-sign replay engine добавлены; signature receipt содержит canonical
post-trigger snapshot из write transaction, history не удерживает web/financial
content bodies. Добавлены Core link/signature commands, Similar decision handoff,
общая history reservation/lifetime и link/order replay (DIV-078). Person names и
dated-card validity загружаются viewport pages через bounded coalescing queue.
Existing/new-type/child EForm handoffs отделены от actual server save; DIV-079
исправляет выбор договора/URL. SQL composition подключает source-shaped WPF свойства,
подтверждения, Similar/rights, lazy подписи, general links и EForm handoffs. Главное
и отдельные окна используют один history engine; names/dated cards/signature rows
ленивые. Sign chooser хранит MessageOnEndSign через отдельный local JSON port.
Readonly B10 save guard проверяет actual identity и отказывает после подключения
B12 dirty guard до реального image-save workflow. Добавлены 14 stage test files;
общий прогон 1402 PASS, полный supervised GUI PASS с actual writes и exit code 0.
Production-ready этим не объявляется. Focused dotnet format + verify и plan
consistency также пройдены. Read-only
SearchLinkedPreviewContext не получает B11 write capability. Исправлено разделение
scalar/table DECLARE: исходный неверный синтаксис воспроизведён на local SQL Server;
это технический дефект; runtime business queries покрыты новыми stage tests.

## Источники и границы

| Задание | Полная цепочка, которую необходимо сохранить |
|---|---|
| a/b: реквизиты | MainFormDialog.On_DocProperties → PropertiesDBDocDialog.DocProperties_Load / UpdateControls / buttonOK_Click / CheckAndSave / SaveDoc / SavePerson → DocumentDALC.GetDocProperties / GetDocPersons / SetDocProperties / SetDocPersons → vwДокументы, ЛицаДокументов и triggers |
| f: похожие | buttonOK_Click → GetSimilarDocs → sp_ПохожиеДокументы → SimilarDocsDialog.FillLV / Search / buttonLeave / buttonMerge; merge передаётся B13, не выполняется автоматически |
| c: форма | MainFormDialog.On_AddDocData / SelectTypeDialog_DialogEvent и On_AddEForm → DocControl.CreateEForm / ShowHTMLDoc → type URL, DocDataDALC.IsDataPresent; metadata и actual external editor — разные контракты |
| d: связи | MainFormDialog.On_LinkDoc → XmlSearchForm → SelectDocUniversalDialog → selected direction → AppEnvironment.CheckLinkDoc → DocLinksDALC.CheckDocLink / AddDocLink; MenuList.LinkTypeDialog_DialogEvent / menuDel_Click и source order actions, SubFormDialog также являются entry points |
| e: подписи | SignDocumentPanel.LoadDocInfo / AddSign / RemoveControl_Click / DeleteSignItem → SelectSignEmployeeDialog → DocSignatureDALC / sp_ПодписиДокумента → tПодписиДокументов_InsteadOfInsDel / _Upd; после receipt: read marks, message и optional end-work |
| f: учёт | BuhParamDocDalc и TransactionDALC, исходные типы/права/receipt; не подменять бухгалтерскую операцию boolean в свойствах |

Main source directories: `Kesco.App.Win.DocView/{Forms,PropertiesDialogs,Dialogs}`,
`Kesco.Lib.Win.Document/{Controls,Select,UndoRedoCommands.cs,DocumentEnvironment.cs}`,
`Kesco.Lib.Win.Data/DALC/{Documents,Directory}`. Properties SQL находится в
**DocumentDALC**, а не в DocDataDALC: последний адаптирует electronic data.
SQL source: экспорт `DbSchemas/01-Документы.schema.sql`; runtime проверять только
на local synthetic stand, не менять objects/columns/triggers и не включать build guards.

## a/b — подтверждённая семантика реквизитов

1. Диалог сначала read-only, кнопка Edit включает draft; Cancel не пишет.
   Type/name/number/date/no-number/protection/description, persons и creator/editor
   audit — отдельные visual sections. Creator/modified timestamps показываются
   в local time, provider хранит server UTC; audit не редактируется пользователем.
2. Persisted custom name отличается от вычисленного caption типа. Legacy trim
   применяется к custom name; number передаётся исходной строкой, окончательная
   нормализация производится исходным trigger. NoNumber — UI flag, отдельной
   колонки нет: persisted number пустой. Nullable date, не DateTime.MinValue в port.
   Schema limits: name nvarchar(100), number nvarchar(50), description nvarchar(500).
3. IsSigns считает все types кроме 101, включая обычный штамп 100. В таком случае
   legacy блокирует type/custom-name/number/date/protection, оставляет description
   и personBlock. Наличие EForm без этой подписи блокирует type. HasName type flag
   управляет custom-name checkbox. Дополнительно server trigger блокирует
   type/number/date при **любой** подписи, включая 101; type при EForm, number
   при auto-number mode 2 + EForm. UI availability не заменяет эти ограничения.
4. Save требует selected type и хотя бы одно лицо. Invalid date — error; empty
   date допускает NULL. Future date требует confirmation, кроме прежней той же
   даты, когда прежний editor — текущий actor. Clock передаётся как captured fact,
   не читается из Domain static clock.
5. Пустой custom-name при HasName требует confirmation, кроме прежнего type,
   если last editor — actor. Empty changed number без NoNumber предлагает выбор;
   letter-only changed number (Regex \d+) имеет отдельный NumberConfirmDialog:
   Yes возвращает к редактированию, No устанавливает NoNumber, Cancel в legacy
   ошибочно может продолжить save. В новой реализации Cancel всегда отменяет
   операцию; решения и исправления — DIV-068.
6. Single person warning: в ветке изменённых реквизитов passport type исключён,
   в ветке только persons/no property change предупреждение unconditional.
   Не унифицировать эти ветки без отдельного DIV. Country mismatch — confirmation,
   не error: счёт/счёт-фактура с известным non-Russian person и invoice/proforma
   без найденного non-Russian person. PersonDALC.CheckPersonsCountry(checkin=true)
   читает current person territory, не историческую карту. Unknown territory не
   интерпретируется как доказанная резидентность. Проверить числовые type constants
   перед provider mapping; проверены: счёт 2283, счёт-фактура 2070, invoice 2071,
   proforma 2284, passport 2167, Russian territory 188. Не брать их из captions.
7. GetDocPersons(doc,date): сохраняет positions, min position для одного person;
   historical validity определяется интервалом card From <= date < To, NULL date
   считает valid. SavePerson меняет **только position=0** selections; role/derived
   persons нельзя удалить обычным editor. Signed person rows дополнительно защищены
   по timestamp. Повторное добавление уже существующего person не меняет его role.
8. Legacy SaveDoc сначала перечитывает ModifiedAt, при более новой дате предлагает
   overwrite; между этим read и UPDATE нет CAS. SetDocProperties и SetDocPersons
   выполняются раздельно. Новая запись: один conditional transaction, сравнение
   full captured values/audit/person facts и текущих capability facts под locks;
   при conflict draft сохраняется, explicit reload не делает save. DIV-067.
   Ограничения signed fields сохраняют исходные значения даже при UI rebuild;
   legacy UpdateControls мог очистить readonly custom name — DIV-069.
9. Server tДокументы_InsUpd: railway types 2140/2144 имеют special number rules,
   2070/2343 требуют цифру, passport 2167 — цифру и дату не позже SavedAt minus
   two days. Для 2144 также duplicate number. Dates зависят от stock/services
   relations; bank-client matching может очищаться при смене type/number/date.
   Native country check сохраняет original TOP1 scalar/checkin relation после
   Agent A remediation. Прежний агентский EXISTS из DIV-071 исторический;
   native query нельзя расширять ради детерминированности. Нулевой результат
   трактуется исходным client warning rule, без новой серверной записи.
   Нормализация/derived RusLat/number-int и audit/rights/UDP остаются в исходном
   trigger. Не воспроизводить эти side effects вторым client pipeline.

## d/e/f — источники серверных правил

- sp_CheckDocsLink: direct duplicate=1, reverse=2, indirect reverse path=3;
  field ID влияет на duplicate. Return code читать после закрытия reader;
  legacy DALC читает output до завершения reader, это не новый контракт.
- sp_MakeDocsLink: оба endpoints видимы; field принадлежит нужному type, signed
  electronic target не меняется; СвязиТиповДокументов задаёт cardinality и ancestor
  matching. Процедура распространяет rights через unprotected chains, вычисляет
  order и может изменять autodate. Link receipt возвращает фактически сохранённую
  relation, не просто true от Exec. Native client не добавляет outer transaction;
  read-only preflight не является atomic CAS. [Исправление](document-link-pattern-restoration.md).
- Link trigger очищает redundant general link при field link, снимает field при
  отсутствии data, обновляет child autodate и accounting/stock correction relations.
  Удаление/order идут через vwСвязиДокументовПорядок, где signed EForm закрывает
  field links. Не делать raw DELETE по любому введённому ID.
- Signature kinds 0/1/2/100/101: primary/final/annul/stamp/internal-use. Final только
  electronic scope; annul только image; stamps требуют geometry/page/zoom и stamp
  permission; одна вставка за раз. Actual employee — SUSER_SID, employee-for —
  captured valid substitution. Server date, не доверенная дата из UI.
- Remove: actual/substitute rights, financial transactions, later signatures,
  signed later derived forms; special server exemptions не переносить в WPF.
  Internal-use removal только original actor. Stamp move — отдельный B12 geometry
  workflow с server restrictions; нельзя UPDATE primary/final/annul для undo.
- TransactionDALC.GetCount считает и основания, и подтверждения, но DeleteTransaction
  удаляет только rows с КодДокументаПодтверждения=document. Trigger подписи блокирует
  final removal именно при таких подтверждаемых транзакциях. vwТранзакции имеет
  отдельные transaction-group роли и альтернативный доступ по подтверждающему
  документу. Не удалять basis rows и не подменять это операциями внешней бухгалтерии.
- sp_ПодписиДокумента полностью прочитана: output -1/0/1/2 задаёт sign capability;
  synthetic rows -1/0 — creator/editor audit, не реальные signatures/undo keys.
  Только последняя non-101 signature получает обычный remove flag, собственные 101
  разрешаются отдельно. Special employee-333 accounting exemption остаётся в SQL.
  Бounded provider должен сохранить эти display/capability rules; raw procedure
  result и output нельзя ошибочно читать как один обычный signature list.
- SignDocumentPanel.AddSign: при sendMessage=false вызывает OnAddedDocSign(remove),
  при true — отмечает read/open message, а его FormClosed вызывает OnAddedDocSign(false).
  Поэтому captured RemoveFromWork теряется при отправке сообщения. Требуется DIV
  перед исправлением, а не утверждение source правильности post-commit orchestration.
  Решение DIV-072: confirmed receipt, наблюдаемые read/end-work, потом explicit message
  editor; failure/cancel позднего шага не повторяет подпись. DIV-073 объединяет
  удаление confirmation transactions и final signature в один conditional transaction;
  basis rows не удаляются, новая transaction revision требует нового подтверждения.
- SignDocumentPanel сначала вызывает save/dirty guard, потом выбор employee-for,
  потом signature. Receipt precedes read marks/message/end-work. Sending message
  opens explicit recipient editor; cancellation последнего шага не отменяет
  уже записанную подпись. Финансовые удаления при снятии final — отдельный явный
  выбор внутри той же conditional transaction, DIV-073. TransactionDALC read/delete
  paths проверены; внешние бухгалтерские write branches остаются отдельным заданием.
  Sign-and-remove предлагается только actual actor, как source chooser; удаляются
  все placements captured workspace employee (MainFormDialog.curEmpID), не employee-for.
  Права этого employee повторно проверяет WorkBatchService. Read/work receipts
  наблюдаются до следующего await/cancellation через SignaturePostCommitService.
- Similar procedure использует type hierarchy, normalized number, configurable
  person/date similarity. NULL date имеет специальную fallback семантику. Result
  содержит Rights и HasData. **Legacy FillLV показывает name/number/description
  даже для Rights=0, только делает строку серой.** Новый hidden-data policy требует
  отдельного DIV до реализации, не утверждать, что SQL был permission filtered.
  DIV-070 реализован в новом Similar reader и generic bounded link/cycle outcomes;
  Hidden Similar rows проверены real SQL rollback test; link cycles дают только
  obstruction kind, без раскрытия path. Local SQL/GUI evidence — в отчёте B11.
  DIV-074 заменяет 100-character person CSV/early varchar conversion на bounded
  XML IDs и Unicode normalization copy. Сохраняется source AND несовпадения
  наборов (subset/superset подходят), ASCII-digit/НомерInt branch, NULL-date fallback,
  unnamed parent expansion и type mode 0/1/2. Страницы до 100, ID order стабилен.
  Merge/use-existing/leave-new/cancel — разные действия, merge executable в B13.

## c/f — уточнённый клиентский контракт веб-форм и бухгалтерии

Sign chooser дополнение: SelectSignEmployeeDialog располагает отдельные кнопки
подписи текущего сотрудника, «подписать и убрать из работы» только для него,
кнопки замещаемых и checkbox сообщения. В chooser checkbox по умолчанию равен
local MessageOnEndSign; только final/annul сохраняют новую настройку до попытки
SQL signature. Primary без chooser (один сотрудник) использует sendMessage=true.
Перенести настройку через Application port и bounded local JSON adapter; импорт
старого профиля относится к B19, default нового профиля false. Не писать настройку
в document transaction/history. DocControl.signDocumentPanel_AddingDocSign также
проверяет совпадение displayed doc/variant; force-save нужен только modified image.
B10 viewer не имеет persistent image edits: его guarded readonly preparation
проверяет текущую identity. При подключении B12 dirty guard readonly fallback
должен отказать до внедрения настоящего save-before-sign workflow, не обходить его.

- Полностью прочитаны DocControl.CreateEForm overloads, browser_DocumentCompleted,
  MainFormDialog.On_AddDocData / On_AddEForm / docControl_DocChanged, DocDataDALC,
  DocTypeDALC.GetSlaveType, URLsDALC и BuhParamDocDALC. DocDataDALC читает наличие
  данных/лиц; клиентского сохранения полей формы в нём нет. Actual server editor
  остаётся внешним портом, не текстовой или HTML-заглушкой с выдуманной записью.
- B11 переносит existing-data selection, authorized missing-data editor handoff,
  выбор нового типа с НаличиеФормы>0/currentperson/docDir, и child-form handoff
  через URLs.КодURL=14. GetSlaveType возвращает contract document ID: сохраняется
  join связей/договора обслуживания/типа основания автооплаты. DIV-079 требует
  исторически задавал явный выбор при нескольких доступных договорах. После
  Agent A contract audit native GetSlaveType возвращает original TOP1 scalar,
  без all-candidates query; корректные query parameters
  и новый original scalar read перед launch сохраняются. Отсутствующие/небезопасные URL — capability limitation.
- Application/SQL возвращают bounded страницы типов/договоров и trusted metadata;
  URI adapter находится в Infrastructure. Core владеет выбором/командами/отменой,
  View — браузером. Page load не является persisted-save receipt. Наблюдение
  сохранения существующей формы проверяет фиксированный document ID в БД.
  Создание нового документа, correlated server-save callback и его post-creation
  work receipt выполняются B13; нельзя доверять произвольному `id` в URL.
- BuhParamDocDALC содержит read-only accounting badges/organization/type queries,
  а не дополнительные editable поля PropertiesDBDocDialog. Существующие B02/B08/B09
  badges сохраняются. В B11 финансовая запись — только явно подтверждённое удаление
  confirmation transactions совместно со снятием final signature (DIV-073).
  Другие внешние бухгалтерские записи не изобретать.
- Кнопка «Права» в PropertiesDBDocDialog.buttonLook_Click открывает именно
  Kesco.Lib.Win.Document.Dialogs.DocUserListDialog, не stamp RightsListDialog.
  DocumentDALC.GetDocRights вызывает sp_ПраваНаДокумент: ПраваДокументы.ТипПрав>0,
  employee Login<>'' и employee!=143, плюс EXISTS raw ДокументыВРаботе для колонки
  «В работе». Перенести read-only точную семантику через bounded authorized pages;
  перед каждой страницей проверять captured document origin. Не превращать список
  в редактор grants и не применять фильтр B06 recipients к этому каталогу.

## Исходная компоновка для следующей visual-фазы

Дополнительный полный call path Links: MainFormDialog.SearchAndLink →
read-only XmlSearchForm/SelectDocUniversalDialog → LinkTypeDialog → CheckLinkDoc /
AddDocLink. LinkTypeDialog показывает два документа вертикально и две роли между
ними: первый является основанием второго либо вытекает из второго. Если обе даты
заданы, более поздний документ не может быть выбран основанием более раннего;
SetToolTip именно отключает кнопку, не просто предупреждает. Null/equal dates не
ограничивают роли. Сохранить правило в Domain/Application для general creation,
не навязывать его form-owned field links. Picker возвращает captured AdHocQuery
origin вместе с revalidated card, а не произвольный ID/direct-access fallback.
MenuList up/down доступны только при LinkSort=0 и видимом соседнем leaf в той же
direct field/type группе. WPF передаёт exact link ID и group, Core/provider
проверяют текущие ревизии; поле формы не удаляется общим popup. Owned chooser/
confirmation удерживают popup от auto-close на deactivation и отменяются при
закрытии владельца. Default sort=2 не должен показывать работающие up/down.
SignDocumentPanel.GetLocalDateTime явно трактует server date как UTC и отображает
локальное время; использовать display converter, не изменять SQL/history дату.

PropertiesDBDocDialog.InitializeComponent и .resx/.ru.resx: client 594×376;
«Документ» слева 266×208 (тип, custom-name checkbox/name, номер, без номера, дата),
справа «Описание» 313×70 и «Лица» 312×132; ниже «Имеют права» на полную ширину,
protection checkbox, две колонки creator/editor + dates, нижние Изменить /
Подтверждаю / Отмена и отдельное открытие документа. В WPF допускается немного
увеличить размеры для современных контролов при сохранении этой иерархии.
Тип/лица выбираются через portable selection ports; retained roles отдельно
защищены. Видимые имена/dated cards ленивые, списки виртуализированы. View не
копирует validation/permission/history правила и не связывает SQL с controls.
После всей логики подключить actual confirmations, Similar, signature chooser,
rights list, Chromium handoffs и stage composition, затем tests/GUI/debug.

## Реализованные контракты и границы следующих этапов

- Links: typed read/check/add/delete/order ports и cycle privacy. DIV-075 native
  strategy05.10.2026 restored: original sp_CheckDocsLink/sp_MakeDocsLink,
  original view DELETE/one-column order UPDATE, no custom graph/outer transaction.
  Captured full preflight и canonical receipts не обещают атомарной авторизации.
  Native desktop create поддерживает только general links; field writes принадлежат
  server web forms. [Source assignment](document-link-pattern-restoration.md).
- Properties: Core Similar warning до write и typed merge handoff в B13 добавлены;
  role/historical-validity display и lazy directory names реализованы. Source-shaped
  View, detached selection/confirmation adapters и SQL stage composition подключены;
  local person chooser явно заменяет только отложенный stand lookup, не server form.
- Signatures: Core dirty/save port, employee/options/remove confirmation ports,
  registration/replay actual IDs и post-write field/capability refresh реализованы.
  Sign chooser/removal/panel View adapters подключены в Main/SubForm. Реальный dirty
  save обязателен при B12 image editing; текущий readonly guard не изображает сохранение.
  Stamp/internal geometry editor/move принадлежит B12, B11 add/remove provider готов.
- Общий history: реквизиты+editable persons — одно атомарное replay action; recheck
  current rights и full expected committed revision реализованы. Core reservation
  блокирует overlapping history actions; SQL composition и async confirmation
  adapter подключены. Runtime property/sign/link/order replay проверен rollback-only
  SQL tests, включая actual new IDs при redo и conflict без потери history.
  Решения DIV-076/077: целое property action, current visible card для Catalog/Search
  при сохранении Work/Shared origin; explicit replay confirmations. Own-sign undo
  сохраняет scope/employee-for/geometry, новый ID/date при redo; financial/foreign
  remove не записывается в undo и всегда инвалидирует redo. Post-trigger snapshot
  подписи возвращается из той же transaction для защиты последующего replay.
- EForm: source analysis и existing/new/child editor handoffs добавлены; actual
  chooser/View/isolated Chromium composition подключена. Server editor — deferred URL gate,
  локальный HTML не подменяет save contract. New-document callback/work placement
  выполняются B13, существующая форма проверяется по фиксированному ID в БД.
- Stage tests/SQL/simulation/GUI → debug выполнены; evidence фиксируется local commit.
  Следующий этап — B13.01/a save-protocol design перед B12 editing.
  Source layout перенесён программным WPF и осмотрен в full stage GUI; exact runtime
  legacy comparison не выполнялся, текущий approximate visual target сохраняется.

Дополнительные source entry points проверены: SubFormDialog.ShowProperties /
PropertiesDBDocDialog_DialogEvent и AddEForm вызывают те же документные workflows.
Современный DocumentWindow передаёт свой immutable origin и independent preview,
владеет child dialogs и дожидается их закрытия до signature/browser/lease disposal.
Main shutdown сначала закрывает эти child workflows/panels, затем общий history.
Signature attempted mutations сигналят в существующую notification queue даже при
смене scope во время отмены; завершённая подпись не повторяется ради обновления.

Текущие visual differences: WPF DataGrid вместо старых ListView/DocBlock, раскрываемая
панель подписей для lazy reads, bounded form-type/contract pages, modern controls/
немного увеличенные размеры. Link role chooser сохраняет две вертикальные карточки
и выбор роли; fresh final review отдельно подтверждается по DIV-075. Explicit child
editor доступен в меню связей; automatic post-save child suggestion остаётся B13.
Процент совпадения и matched runtime screenshot parity не измерены. Modern
properties/rights/signatures/link role checkpoints осмотрены в full finite GUI;
source layout review принят в пределах текущего approximate visual target.

## Архитектура и последовательность всей логики

1. Domain: immutable property values/snapshot/draft, named confirmation/error
   decisions, original person roles, explicit editable fields. Validation принимает
   captured type/person/date facts, не WPF/SQL/clock/URL. Реализовать a/b; не писать
   новые stage tests до полного завершения a–f и visual alignment.
2. Application: guarded read/review/save ports. Review фиксирует draft + полный
   snapshot + facts и необходимые confirmation IDs. Правка любого ввода делает
   approval недействительным. Save повторно читает текущие facts, provider CAS
   защищает последующее окно гонки. Write/no-op/conflict/denied/uncertain outcomes
   различаются; uncertain нельзя автоматически повторять.
3. SQL provider: parameterized SQL2008R2, DataAccess.WriteAsync с одной transaction;
   captured DocumentReadContext recheck, read-only shared origin не разрешает
   запись. Locks document/person/signature/data/authorization facts в стабильном
   порядке, null-safe сравнение всех исходных значений, не только timestamp.
   Writable views + исходные triggers; max bounds до materialization. Полный
   committed snapshot receipt должен отражать server normalization/audit.
4. Similar/links: bounded authorized result, immutable root/target/relation scope,
   typed direction и field ID, explicit confirm; no implicit Found writes. Не
   выдумывать flatten cardinality/cycle rule; actual source procedure решает.
5. Signatures: отдельный read capability + add/remove workflow/receipt. B10 typed
   image/data identity обязателен. Recheck substitution, dirty guard и scope;
   post-commit read/message/work steps отдельно наблюдаются и не повторяют sign.
6. Forms/accounting: разграничить neutral local metadata и внешний web editor.
   Согласованный Chromium/HTTP/stdio adapter переиспользуется. Production URLs
   отложены; без server contract показывать capability limitation, не выдавать
   локальный HTML за форму. Accounting write semantics сначала полностью прочитать
   в TransactionDALC и relevant triggers; synthetic accounting adapter явный.
7. Core MVVM: DocumentPropertiesViewModel с detached draft, read/edit/review/
   confirming/saving/conflict/uncertain states, bound commands и cancellation.
   Confirmation принимает captured review, не текущие TextBox значения. Один
   owned async operation/queue, logger, no timers. Close/cancel не теряет uncertain
   receipt и не оставляет необозреваемую background task.
8. После всей логики — WPF visual: source grouped requisites/persons/protection/
   audit/edit/save/cancel, Similar list и signature employee chooser. C# only,
   примерно 80% recognizable layout, lazy lookup/list, main 25%/maximized intact.
9. Затем все tests/SQL/simulation/GUI → debug → local commit → B12. До следующего
   этапа явно сверить a–f coverage с command/context inventory и открытыми gates.

## Приёмка

Stand fixture adjustment discovered during B11 GUI validation (03.10.2026):
the original person DELETE trigger forbids removing the final document person.
Document 125 therefore retains synthetic persons 1/2 as a persistent valid B11
fixture. Initialize these rows idempotently; GUI cleanup restores captured
metadata/audit of documents 125/126 and removes its own signatures/links, but never disables triggers or
attempts to restore an invalid empty-person document. SQL tests run rollback-only
and capture this baseline rather than assuming empty person rows. This is a
stand-data correction, not a changed production rule or a DIV.

- Domain/Application: field limits/nulls/type switches/readonly preservation,
  name/future-date/number/single-person/country confirmations, approval invalidation,
  original derived persons, no-op, conflict, cancellation/deadline/uncertain receipt.
- SQL rollback only, original triggers: atomic metadata+persons rollback, same
  timestamp/different values race, revoked exact context/shared grants, signed
  type/number/date NULL transitions, auto-number lock, server normalized receipt.
- Links: same/reverse/indirect/field cardinality, duplicate concurrent write, hidden
  target, protected rights propagation, ordering/deletion signed target, receipt
  after trigger effects. Test fixture не обходит triggers ради success.
- Signatures: form/image kinds, actual/substitute/revoked actor, stamps geometry,
  future dates and actual original server constraints, later signatures/transactions/
  derived forms, post-commit failure/cancel без повторной подписи.
- Supervised GUI: view→edit→cancel; edit→review→save; rejected number/future-date;
  concurrent edit→conflict→explicit reload; add/remove link; sign/annul/readonly;
  unexpected dialog/dropdown и owner close terminate within finite supervisor.
- Production external forms/accounting/runtime SQL2008R2 остаются named gates,
  не заменяют local Application/server rule validation. Схема и build guards
  не меняются. Статус только после выполнения, не по этому плану.
