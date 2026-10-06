# B-UI-04 — закончить визуал готовых каталогов, поиска и папок (примерно 8 часов)

Назначение пользователя 06.10.2026 23:55 МСК. Ветка `codex/agent-b-legacy-ui`, основа9df99206918bba8001c312b204d9ca4033688c06. Активный самостоятельный пакет, заменяющий ожидание после B-UI-03.
Цель — исправить оставшиеся реальные визуальные различия в законченных сценариях, включая вложенные меню. Прежние принятые правки сохранять.8 часов — ориентир объёма, не повод искусственно менять правильные формы или повторять тесты.

## Область

[Whitelist revision5](ui-parity-initial-whitelist.json): **31 exact View** Catalog/Folders/SourceSearch/готовых search editors. Разрешены визуальные выражения существующих вложенных ContextMenu/Popup, созданных ВНУТРИ этих файлов; прежняя пометка inventory A_OWNED для них не запрещает этот узкий визуальный объём. Не даёт права на новые команды/внешние shared controls.
MainWindow4/Content/Messages/Signatures и metadata6 теперь у А;5 прежних неподтверждённых форм (FoundSearch2/Lookup/QueryReview/SharedMembership) тоже исключены. Не менять их ни для проверки, ни для «общего стиля».
Controls/LegacyParityVisuals.cs и CommandIcons.cs frozen. Допустим новый `src/DocView.Presentation.Wpf/Controls/CompletedDialogVisuals.cs`, используемый только31 assigned Views: только явные локальные визуальные настройки, без global implicit styles, событий, бизнес-логики и изменений shared resources. Не добавлять helper, если достаточно локальных свойств.

## Порядок реализации — без остановки после каждой формы

### 1. Законченный поиск и вложенные меню

SourceSearchWindow: normal/saved/read-only, совместное положение tab/list/summary/footer и статус/объяснение. SearchSaveAs/QueryName/Decision: длинное имя/ошибка/confirm, нижние actions должны оставаться доступны при исходной компактной ширине. SearchDocumentPicker/LinkedDocument/Persons/SingleCatalog: читаемые captions/колонки и существующие контекстные команды.
У SearchEmployees/Persons и соответствующих picker окон проверить именно открытый native Popup/ContextMenu: шрифт, ширина, длинная подпись, выбранное/disabled состояние, меню в пределах рабочего экрана. Сохранить input routing, default/cancel, command order и enabled predicates. Б не добавляет user-card links или внешние handlers.
Исправлять выявленные реальные различия относительно source и approved replacement, включая local font/background/padding/headers/column sizing/wrapping/placement. Не превращать задачу в новый прогон уже закрытых26/20 состояний.

### 2. Каталог и справочники

Приоритет StoragePickerWindow: в предыдущем review status тесно расположен снизу — сделать читаемую композицию list/status/footer при source-sized и минимальном client, длинном пути/ошибке/пустом списке, не удаляя paging.
PrintedFormPicker: довести открытые context page actions и длинные scopes/rows; сохранить ранее исправленную wrapping strip. TypeSelection/DocumentTypePicker: реальные completed children/synonyms/search-flags variants, подписи/группы/согласованные высоты, без повторения отвергнутой подмены binding/scrolling.
CurrentOrganization/CatalogPreferences/CatalogShare: существующие empty/error/disabled/long Russian states, локальное source оформление и согласованная сетка buttons. Не менять read limits/selection/continuation entries ради картинки.

### 3. Папки и общие папки в разрешённом scope

FolderRules/RuleEditor/RuleApply: сформировать цельную source-shaped композицию заголовка/списка/условий/status/actions; не потерять исправленный gap chooser и inherited disabled/name policy. Длинный путь, несколько строк статуса и минимальная ширина не должны перекрывать поля/actions.
SharedFolderAccess: существующие readonly/confirmed access rows; читаемые columns и длинное имя без раскрытия дополнительных персональных сведений/прав. FolderName/Delete: сохранить meaningful warning/validation и компактные действия, исправлять только остаточные визуальные дефекты.
FolderMove — legacy drag/drop не имеет отдельного matching window. Разрешена только компактная согласованная визуальная адаптация УЖЕ существующего accessible dialog; пометить APPROVED_REPLACEMENT/SOURCE_REFERENCE_ONLY, не выдумывать legacy runtime pair и не заменять его drag/drop поведением.

### 4. Общая доводка в тех же границах

Сопоставить готовые SearchText/Number/Interval/Description/Choice/Storage/PrintedForms/DocumentIds с наследуемым source layout. Исправить только оставшиеся clipping/overlap, неконсистентные группы, status/footer и реальные ошибки resize; уже правильную форму оставить без diff с коротким обоснованием.
Не добавлять декоративные пустые кнопки, placeholder business data или новые варианты поведения. При functional gap записать precise owner A request и продолжить другие готовые формы. Недоступность legacy executable/high DPI не блокирует обычную visual implementation.

## Условия приёмки

Для каждого изменённого семейства: точный legacy class/Designer/resx/runtime source и actual submodule SHA; конкретная разница before→after; реальный просмотр сопоставимых native screenshot. При отсутствии matched legacy executable явно SOURCE_REFERENCE_ONLY. Использовать текущие безопасные synthetic ports/fixture, реальную View и её public controller; не подменять приложение статическим макетом.
Минимум по реальному риску: исходный/минимальный размер, длинная строка, пустое/disabled/error состояние там, где затронуто. Проверить native Tab/Enter/Escape, открытое popup/menu и owner-close только для изменённых маршрутов. Текст/кнопки доступны; bounded paging/virtualization не ослаблены.
DPI100% реально зафиксировать.125/150/200% только если штатный разрешённый native setup доступен: не менять глобальные OS/DPI/monitor настройки и не увеличивать PNG. Зафиксировать blocker один раз, продолжать; не расходовать этап на недоступный стенд.

## Проверки и время

Ориентир0.5–1ч определить остатки,5–6ч реальные View corrections,1–1.5ч итоговые scoped build/GUI/handoff. Восемь часов не надо заполнять повторными отчётами или тестами. Если все доступные исправления закончены раньше — честно сдать, не создавать косметический churn.
Один focused format/verify + Release build в конце согласованного набора; сборки по мере необходимости допустимы. Существующие portable regressions только по затронутым семействам. Не полный2141 suite; не повторять B-UI-02/B-UI-03 whole matrix. После узкого исправления повторить его affected states.
Сначала исправления всего семейства, затем его GUI; не полный цикл после каждого margin. Новые tools только tools/validation/ui-parity/** поверх неизменного finite supervisor; не ослаблять assertions. Общий desktop/SQL fixture через exclusive lease из [правил](desktop-night-coordination-2026-10-06.md); пока занят — исходники/визуал других форм, без ввода в чужой процесс.
В docs/ui-parity/dialogs-final/ сохранить компактные handoff.md/comparison.csv/validation.json: actual product/test/evidence SHA, изменения/retained differences, что реально просмотрено, результаты/первые failures, desktop release. Обновить inventory только с точными statuses, а не массовым ACCEPTED.

## Публикация и сохранность

Обычные commits/push только своей ветки, итоговый remote verification и review всего пакета. По промежуточным commits не останавливаться. Coordinator state/ownership/whitelist не править.
Evidence только безопасное synthetic: pinned commit/path/hash, доступные координатору actual PNG. Дополнить172 существующих integration exclusions новыми exact paths; старую evidence сохранить. Скриншоты и контейнеры с ними не должны попасть в итоговое integration/main дерево; продуктовые icons не исключать автоматически. Не force/rewrite историю.
Новый функционал/модели/handlers/SQL/права/выбор/visibility/lifecycle у А. B14/browser/native gates, DB/schema checks, full-page-cache default и общие resources не менять.
