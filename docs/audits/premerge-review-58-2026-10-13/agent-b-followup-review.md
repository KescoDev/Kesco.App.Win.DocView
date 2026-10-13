# Проверка Б58 — 13.10.2026
Результат: **SCOPED_ACCEPTED_WITH_WORKFLOW_PRODUCER_FOLLOWUP**. Product merge не выполнялся. R58-03 закрыт scoped; R58-02 закрыт только для проверенных основных producers, standalone workflow route требует узкого дополнения.

## Pins / проверка доказательств
Б report HEAD cb56079f0525fddf9d2c1967846d845542d1f2cf. Source/helper afa4c159228096f14d40678bca0d00320ac85a8b; product4698064e7a52a43cf7596370f6cb0eb637e756f1. После product pin менялись только proof helper/docs. А в evidence — frozen6ffa3a690ddbf732ac990e708754bde75e74577f, не его новая версия.
Проверены весь новый product diff, targeted tests, report.md/json, test-receipts, native-forms-proof и overlay manifest:51 A source/test blobs совпадают с frozen tree, B own overlays и helper blobs совпадают с опубликованными. Зафиксирован staged combined tree8472cc2d9943fafd89b145cef2fe6662d0d82d47; это не clean B HEAD, SourceVersion cfccebdc сам по себе его не идентифицирует.
В receipts по178 passed/0failed/0skipped Managed и Native. Native proof Passed=true:8 initial GET cases, delayed main-load wait/release, две панели, idle ws/poll SignalR, actions/popup/input diagnostics. Ввод posted native messages, не hardware; production domain incident UNKNOWN.
Координатор Windows/.NET tests не запускал; проверены source и опубликованные evidence. Protected blob abf9a00dd0f61be53ee2f8530d805368d6b83e76 неизменен по metadata.

## Принято
- R58-03: EngineForDocument согласован с builder по fragment. Фактический GET не содержит fragment; legacy string semantics сохранены. Runtime MSHTML, Chromium adapter unit; не заявляется actual Chromium runtime.
- R58-02: Preview/session/detail, thumbnail, editor rendering/detail/annotation, signature VM и ElectronicFormViewModel выполняют RoutePanel внутри actual операции. EditingSession.Pending переносит GUID через channel, unbound/background requests снимают inherited route. Указанный Core/API scope принят.
- ElectronicFormDisplay требует ровно зарегистрированный ContentControl. А уже опубликовал регистрации standalone workflow/EmployeeProfileWindow в1a9b5379d9f8507a2cdad4fc77ac99084079fa68, handoff docs/handoffs/agent-a-58/panel-registration.md. Этого pin не было в B final combined tests; финальная приёмка А остаётся открытой.

## Остаток R58-02 / Б / P1 в рамках текущего merge gate
В ElectronicFormCreationViewModel методы TypesAsync, ContractsAsync, NewAsync, ChildAsync, RecheckAsync, а в ElectronicFormEditorViewModel OpenAsync, ObserveAsync, RecheckAsync по-прежнему не вызывают RoutePanel. Новый A workflow constructor связывает эти VM с Browser/List, но handlers/InitializeAsync исполняют исходные команды без route. Поэтому до ShowEditorAsync actual SQL списка типов/договоров и подготовки/проверки формы остаётся unowned либо наследует чужой caller route. Сам EnterPanelLoadingAsync в Display покрывает только последующую browser loading фазу.
Это конкретный оставшийся consumer, а не требование переписать всю систему ожидания. [Дополнение Б](../../tasks/agent-b-workflow-panel-followup-58-2026-10-13.md) — те же ветка/пакет. А не правит B Core VM параллельно.

## Документация / прочее
В B docs/handoffs/agent-b-58/producers-browser.md строка Signature load/add/remove ошибочно называет DocumentSignaturePanelViewModel. Фактический producer и binding А — **DocumentSignaturesViewModel (Active)**. Исправлена координатором только таблица в ветке Б; код здесь правильный.
Новый A native icon resource contract доступен в1a9b5379: исходный Assets/Shell/DocView.ico и resource DocView.LegacyIcon. Б может подготовить native hooks и точный browser csproj patch для А; shared project ownership не меняется. Не считать отсутствие данного handoff в старом frozen6ffa основанием ждать теперь.
R58-01 А опубликовал implementation, но это не итоговая проверка А: stamp/UI/dirty/mixed/deferred и final combined acceptance остаются у него. Самостоятельного merge после B review нет. Cold PDF/XObject/реальный SignalR остаются прежним backlog, факсы paused, публикация дистрибутива не назначалась.
