# A-FORMS-UI-50 — формы, фокус и legacy панели

Назначение12.10.2026 14:39 МСК. Ветка **codex/agent-a-forms-ui-2026-10-12**, baseline **8b1832f3f1c735c121bb5319a9e088c21e20da5f**.
Обязателен [общий plan и ownership](parallel-forms-found-tiff-2026-10-12.md). Прежний push в codex/docview-rewrite прекращён. Б активен в своей отдельной ветке.

## Перенос текущей работы и scope

Продолжить детальные требования [основного L49](agent-a-legacy-interaction-2026-10-12.md) и [дополнения](agent-a-legacy-interaction-followup-2026-10-12.md), **только пункты А**:
- L49-01: foreground/focus после закрытия всех дочерних окон, ownership и async teardown.
- L49-02: отказы загрузки, неработающие скрипты, исчезновение уже Loaded электронной формы; не приписывать EOF SignalR без доказательства.
- L49-03: legacy ListView вариантов изображения/электронной формы.
- L49-04: вид/функциональность подписей документа и изображения.
- L49-05: полноценная legacy работа с внешними файлами/системными и сканерными папками, с сохранением скрытого Shared.Roots.
- L49-06: поле масштаба в read-only просмотре, совместимое с текущим zoom/fit state.
- L49-08: достаточная browser/form диагностика до фактического JSONL.
- L49-09: курсор **загрузки основного документа формы**, в собственном view scope; SignalR подключается самостоятельно после load и не управляет waiting cursor.

**L49-07 полностью передан Б**, вместе с Wang/TIFF/stamp-render fixes и диагностикой. UI подписей у А, растровое наложение штампов/SourceEvidence у Б. Общий DB wait/DatabaseActivity и визуал Found списка — Б. Не выполнять эти пункты параллельно и не переписывать их файлы. Уже начатые изменения сохранить и передать exact handoff по плану.

Приоритет: причинные формы/JS/late-exit/diagnostics и focus(P1) → loading cursor/zoom → остальные legacy панели/папки. Не отменять незавершённые пункты при ротации ветки.
По двум новым журналам подтверждены Navigate20004ms cancellation и два EOF примерно через10s после Loaded; причина host exit неизвестна. Нужны native exit/abort/cancel инициатор, связывание DocId/BrowserSessionId/NavId, ошибки JS/resource/HTTP и сохранение host stderr в общий bounded diagnostic pipeline. Не отключать TLS/политики/SignalR и не подменять исправление blanket увеличением timeout.
Loaded/fixture/build PASS не доказывают реальную работоспособность web-формы. Прежние подробные критерии L49 действуют, кроме изменённого ownership.

## Работа со стыками Б

MainWindow.cs/общий composition у А: применить узкий обоснованный Found-grid/transition wiring по exact request Б, если ему необходим этот файл; не менять B-owned helper/профили. Зафиксировать applied commit/контракт в своём handoff. Не делать merge всей moving ветки Б. Общий cursor контракт согласовать через отчёты, не вводить второй глобальный resetter.
Отслеживать docs/handoffs/agent-b-found-tiff-50/integration-request.md в назначенной B-ветке по мере checkpoint/handoff, не ждать постоянно и не блокировать независимые исправления.
Собственные requests: docs/handoffs/agent-a-forms-ui-50/integration-request.md.

## Приёмка/сдача

Focused Release WPF+browser bundle, portable lifecycle/zoom/context tests и конечные GUI сценарии своего scope. Explicit SignalR fixture с соединением после load, loaded idle>30s, slow load>20s, JS error/resource failure, closed/abort/host exit различимы в JSONL. Реальная форма отдельно PASS/PARTIAL; no source files/remote access ≠ blocked entire task.
Legacy mapping и before/after screenshots просмотреть, не заявлять parity по class name. Проверка focus не должна сама поднимать DocView перед assertion. Сохранять dirty guards и no data loss.
Отчёт **docs/audits/agent-a-forms-ui-50-2026-10-12/report.md и report.json**: exact product/runtime pins, L49 статусы, build/test/GUI evidence, legacy mapping, browser log coverage, остатки и применённые/ожидающие integration requests.
Ordinary push только своей новой ветки; после сдачи остановиться. AGENTS/START/state не редактировать. Факсы/close122 и остальные ограничения общего плана сохраняются.
