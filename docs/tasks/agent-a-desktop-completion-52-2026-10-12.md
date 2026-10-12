# A52 — общий cursor, foreground и новый WPF dispatcher incident
Ветка **codex/agent-a-forms-ui-2026-10-12**. Продолжить проверенный HEAD **ad36c7f927f12d9bff086b6785b710f6f9c3b397**, не создавать новую ветку.
Обязателен [общий план revision52](parallel-completion-52-2026-10-12.md); он уточняет прежние ownership/WAIT.
Приоритет: A52-01 общий cursor → A52-02 новый dispatcher incident → A52-03 foreground → целевая browser/regression проверка. Не объявлять весь A50 принятым.

## A52-01 — реально подключить общий курсор и логирование
1. По точному разрешению плана перенести два frozen B cursor files из 65bd17202baab049b58a4ec9799bb747519ffe77, проверить blob identities, отдельный dependency commit. Не менять их реализацию и не импортировать прочий B source.
2. Применить собственный docs/handoffs/agent-a-forms-ui-50/common-cursor-after-b.patch к своим Program.Startup/ElectronicFormDisplay. Проверить ownership и lifetime borrowed logger, detach до sink disposal, scope при success/error/cancel/switch/close. Patch-check сам по себе не PASS.
3. Ожидание охватывает фактическую подготовку/основную загрузку формы и необходимый cancel/cleanup; URL SQL uses DB scope. После main-document Loaded scope отпускается. SignalR connect/reconnect/idle не включает и не удерживает ожидание.
4. Прогнать **собранное приложение**, а не только arbiter fixture: медленная DB + форма, два порядка completion, switch A→B/cancel/close, ошибка/таймаут, курсор над WPF и встроенным native HWND. Страницу после load оставить с SignalR. Проверить что global wait не сбрасывается локальным native cursor, и что после всех scopes курсор default.
5. В обычном JSONL убедиться, что production startup подключил event2390, видны owner/scope/count и конечный drain. Разделять реальный SQL и synthetic provider, не выдавать последний за SQL integration.
6. Реальная проблемная web-форма, если уже доступна на стенде, проверяется штатным разрешённым маршрутом. Недоступность original domain URL не блокирует остальные fixes, статус REAL_NOT_VERIFIED; не запрашивать credentials или production changes.

## A52-02 — новый критический WPF сбой, отдельный от close122
Факты двух предоставленных JSONL: документ3863971/image11464, generation1008/16visible в **15:07:32.867 МСК 12.10.2026**; последняя Content.ImagePage SQL завершилась за11.2529ms. **15:07:33.038–15:07:41.906** десять Fatal UI InvalidOperationException/HResult0x80131509: «Работа диспетчера приостановлена, но сообщения по-прежнему обрабатываются». StackFrames только WndProc/InternalRealCall/TryCatchWhen. В15:08:03.943 записан следующий viewport1009. Это не доказанный SQL deadlock, codec hang или конкретный reentrant caller.
1. Исследовать DesktopExceptionObserver, layout/native message dispatch, resize hooks/splitter/lifetime и общий cursor interaction. Не читать protected host. Не исправлять недоказанную причину отключением Dispatcher guards или swallowing exceptions/DoEvents.
2. Отдельно устранить доказанную слабость аварийного пути: первый fatal фиксирует состояние один раз, отменяет/завершает собственную работу согласованно; повторный UiFailure не запускает main.Close рекурсивно/многократно. Завершение должно быть конечным и сохранять первое исключение; контролируемый fallback не убивает чужие процессы и не создаёт новый бесконечный shutdown wait. Не прятать дефект простым args.Handled=true с продолжением обычной работы.
3. Сохранить полный exception stack/inner chain (вместо только трёх method names), thread/dispatcher state, first-vs-repeat/shutdown phase и correlation с resize/viewport/DB/page scopes. Существующий common ILogger; не дублировать logging pipeline. При необходимости generic exception projection — exact request владельцу Б, а локальные scalar поля в событии принадлежат А.
4. На причинную репродукцию — до60 минут активного расследования. Если причина не установлена, зафиксировать обследованные пути и UNKNOWN_CAUSE, завершить first-fatal protection/диагностику и перейти дальше; не расходовать весь пакет на попытки повторить редкий hang. Это лимит нового исследования, не оправдание ложного FIXED.
5. Целевые собственные GUI/injected-failure проверки: исключение при активной загрузке/resize; повторные fatal не образуют cascade; лог доходит до диска, UI/worker teardown имеет фактический исход. Injection проверяет обработчик, не доказывает устранение исходной причины.
6. Если причина уходит в B-owned thumbnail file, передать точный причинный hunk/reproducer Б через handoff; самому не править его файл.

## A52-03 — возврат фокуса, реальная проверка
1. Предыдущий probe InteractiveChildForegroundUnavailable дал **0 успешных route assertions**. Не повторять тот же harness бесконечно. Сначала preflight interactive desktop; не менять RDP/ОС/policies и не захватывать чужой ввод ради теста.
2. В доступном сеансе проверить реальные owned child routes: поиск, типовой модальный диалог, вложенный диалог, employee profile/native child, async close с disabled owner; OK/Cancel/Escape/X. После close ожидается нужное окно DocView, а не окно постороннего приложения.
3. Негативный сценарий: пользователь намеренно Alt-Tab в другое приложение во время ожидания — DocView не отбирает foreground. Не активировать DocView из теста непосредственно перед assertion. Отменённое закрытие правильно переармирует наблюдение.
4. Причинные исправления принадлежат А. Если input desktop недоступен после одной конечной проверки, отметить ENVIRONMENT_BLOCKED с конкретной причиной/короткими ручными шагами и продолжить код/handler tests. Не объявлять feature PASS и не вводить Topmost/AttachThreadInput/таймер повторной активации.

## Регрессии, оставшиеся A50 и сдача
- Проверить consistent Browser.Contracts protocol v2 + LegacyHost/CEF/main app bundle. Build обоих hosts; runtime backend-coverage честно указать.
- Повторить только затронутые сценарии: main load >20s, JS onload/button/input, SignalR post-load, late own-host exit/cancel и close. Original EOF cause остаётся UNKNOWN до доказательства.
- Сохранить работающие A50 ListView вариантов, подписи, zoom, local folders. Оставшиеся DPI/UNC/scanner/domain parity, local Save contract не скрывать; это не поручение обходить ADR0007/перезаписывать пользовательские файлы. Факсы/старый close122 не возобновлять.
- Единственный владелец общего DIV ledger сейчас А: записать утверждённое пользователем B51 base-only thumbnail отличие из handoff Б, выбрав свободный ID; не менять ранее утверждённую семантику других операций.
- Новый отчёт **docs/audits/agent-a-desktop-completion-52-2026-10-12/report.md и report.json**: статусы A52-01/02/03; exact source/tree/runtime/worker identity, frozen dependency blobs, build/test receipts, actual GUI assertions, полный статус исходного incident отдельно от handler protection, остатки A50 и environment gates.
- Handoff **docs/handoffs/agent-a-desktop-completion-52/integration-request.md** только для новых фактических стыков. Готовый, но неприменённый собственный patch не считается результатом.
Обычные commit/push в ту же A-ветку, затем review. Integration/main/чужую ветку не менять.
