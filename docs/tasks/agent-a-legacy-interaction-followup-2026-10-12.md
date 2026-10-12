> **Revision50, 12.10.2026 14:39:** распределение и ветки изменены: [общий план](parallel-forms-found-tiff-2026-10-12.md). А выполняет L49-01…06/08/09 в codex/agent-a-forms-ui-2026-10-12; L49-07/TIFF/stamp read-render передан Б в codex/agent-b-found-tiff-2026-10-12. Общий DB cursor/Found — Б. Старые разрешения integration push/WAIT/единственного A ownership ниже отменены в этих частях. Исходные TIFF недоступны, новые требования диагностики — в задании Б.

# A-LEGACY-INTERACTION-49 — дополнение 12.10.2026 14:22–14:25 МСК

Обязательно вместе с [основным заданием](agent-a-legacy-interaction-2026-10-12.md); А продолжает **codex/docview-rewrite**, Б WAIT. Новых веток/параллельного владельца нет.
[Разбор двух приложенных журналов](../audits/electronic-forms-tiff-2026-10-12/triage.md) — исходные факты и точные строки. Код сверялся на bc8b6f46dcee5fa99acac4f7fa9130a14a3e1f7f; пакет пользователя ещё необходимо идентифицировать.
Это расширение, не отмена пяти L49-01…05. Порядок: L49-02/L49-08/L49-09 (формы, диагностика, курсор) и L49-01(P1) → L49-07(P1 TIFF) → L49-06(масштаб) → остальные legacy панели/папки. Уже начатое причинное исправление P1 довести до проверяемого checkpoint, не бросать и не откатывать.

## L49-02 расширен — три разных отказа электронных форм

Теперь обязательно закрыть отдельно: (a) ошибка начальной загрузки; (b) загруженная форма с неработающими скриптами; (c) исчезновение уже загруженной формы, по наблюдению пользователя после самостоятельного установления SignalR соединения страницей.
SignalR не реализуется DocView и не входит в UI-индикатор загрузки. Не объединять эти три состояния в один timeout.

По журналу: Navigate20004ms заканчивается TaskCanceledException; ещё два Navigate отменены через10171/5738ms без записанной причины. Два уже Loaded browser sessions теряют IPC примерно через10s, без предшествующего записанного Close. Сначала диагностировать host lifecycle, Abort/Dispose/Exit/cancellation/timer и исходное действие страницы; связь с SignalR подтвердить evidence.
Сверить OwnedBrowserProcess.SendAsync(20s), NativeBrowserView(65s overall), LegacyHost startup40s и их время жизни. Отдельно изучить WM_CLOSE/WM_PARENTNOTIFY/PageClosing, iframe/window close, document replacement и ошибочную интерпретацию дочернего события как закрытия всей формы. Не удалять deadlines/ownership проверки и не лечить всё увеличением одного timeout.
Нужны независимые состояния command ack, main-frame document loading/loaded/failed, background network, resize/focus acknowledgements и process lifetime. Ready после Resize не означает ни новый документ, ни его unload.

Приёмка: медленная, но допустимая загрузка >20s; настоящий HTTP/navigation отказ; отмена пользователем/сменой документа; статичная loaded форма с idle >30s; та же fixture с действительным persistent SignalR соединением, подключаемым самой страницей ПОСЛЕ load; disconnect/reconnect. Для long polling/WebSocket/SSE проверять реально используемые transports и фиксировать остальные NOT_RUN, не изображать весь SignalR одним setTimeout. Форма остаётся видимой/работоспособной, ввод и документы не теряются. Затем реальная пользовательская проблемная форма; без неё PARTIAL. Новая диагностика должна различать штатное Close и неожиданный EOF/exit.

## L49-08 — расширить логирование электронных форм (обязательно)

Цель: по ОДНОМУ пользовательскому журналу можно восстановить выбор формы → host/start → navigate → main-frame load → JS/resource/network события → hide/clear/dispose/exit и определить инициатора отказа. Проверить цепочку до фактического JSONL, а не только вызовы ILogger.
Работать через общий logging/diagnostic pipeline и существующий host IPC; stdout остаётся только фреймированным протоколом, не печатать туда текст. Host/client/contracts собирать согласованным комплектом.

Обязательные поля и события:
1. Сквозные BrowserSessionId/NavigationId/CommandId/ParentOperationId, Window/Surface identity, DocumentId/variant key, generation; отдельные AppProcessId и BrowserProcessId+starttime, engine, build/source/package/component version/hash. Не подменять сквозную связь временно близкими OperationId.
2. Выбор/разрешение фактического URL, адрес до/после redirect и frame identity/main-frame flag, engine/version/documentMode/compatMode/effective emulation/релевантные настройки; последовательность navigation/start/load/error и elapsed. Current raw console/local-file policy сохраняется: доступные фактические адреса и ошибки без маскирования. В Git — только безопасные receipts/сводки.
3. Script errors: message/source URL/line/column/code/stack, когда engine их предоставляет; resource/navigation failures: URL/method/status/native error/HResult/redirect/cancel reason, frame и duration. Не утверждать HTTP200 по одному DocumentCompleted. При технически недоступном поле записывать availability/reason; не придумывать значения и не подменять event hooks догадками.
4. Close/Clear/Detach/Dispose/Abort/Cancellation: инициатор, причина, old/new context, deadline kind/value/start/expiration, user/superseded/shutdown/timeout/transportFailure; process exit requested vs observed, code/HResult/signal where available, lifetime, queue/pipe failure, crash indication. Нормальный EOF после подтверждённого Close не должен выглядеть необъяснимой warning-аварией. Unexpected EOF сохранить как ошибку с контекстом.
5. Browser host stderr/native failure сейчас дренируется и выбрасывается. Добавить bounded диагностическую доставку/хвост в общий файл, сохранив непрерывный drain и ownership; не создавать второй несвязанный логгер, не блокировать UI/IPC из-за логов. В LegacyHost.Main/RunAsync не терять первичную exception reason при exit.
6. Network/SignalR: наблюдаемые URL, transport, connect/reconnect/disconnect/error/close code и время, связанные с BrowserSessionId. Не вмешиваться в работу соединения и не заменять JS-библиотеку. Если legacy engine не даёт достоверно наблюдать SignalR без изменения страницы, явно указать границу и использовать совместимую локальную fixture/доступные сетевые события; generic connection ≠ подтверждённый SignalR handshake. Не добавлять всесильный page→native bridge.
7. UI view visibility/content replacement и navigation busy scope enter/leave с причиной. Отдельный явный end/result для каждой начатой загрузки, включая cancel/timeout/late host exit. Не превращать каждую Resize ack в Loaded/Failed.

Сохранить console human filters и полное file admission независимо от них. Повторяющиеся noisy события/объёмы ограничивать прозрачным accounting (capture limits/truncation/drop counters), не скрывать первичную ошибку, причины окончания и сквозные IDs. Не собирать бесконечные payload/видеоданные/SignalR heartbeat bodies. Credentials/raw policy не менять, exports/mail самостоятельны.
Не разрешать произвольную reflection-сериализацию любых state объектов: необходимые DTO раскладывать в именованные bounded primitive fields. Регрессии проверяют, что в JSON действительно есть нужные значения, а не '[Some.Type]'.

Приёмка логирования: actual host/client fixture с JS exception, resource404/navigation error, delayed load, explicit cancellation, штатным закрытием, неожиданным host exit/IPC failure, loaded idle и SignalR route. Журнал должен позволять различить их без чтения исходника/угадывания. Записать до/после coverage table, exact receipts и NOT_AVAILABLE поля. Достаточные focused проверки, не полный browser security/benchmark проект.

## L49-09 — курсор ожидания загрузки электронной формы

**Уточнение пользователя14:25: SignalR устанавливается самой формой после завершения её загрузки и никак не связано с курсором ожидания.**

Показывать ожидание с начала пользовательской загрузки формы: разрешение адреса/DB, старт host, навигация и загрузка основного документа. Снимать при завершении этой загрузки, ошибке, отмене или завершённом закрытии; выбранное событие готовности основного документа обосновать engine/legacy контрактом.
**Не ждать network-idle, завершения SignalR/WebSocket/SSE/long polling и не включать ожидание при background connect/reconnect/heartbeat.** Не считать persistent network activity незавершённой UI загрузкой.
Согласовать с DB-WAIT-CURSOR-01 через общий механизм владения busy scopes: завершение формы не сбрасывает активный SQL/другую foreground операцию; nested/parallel/late completion не залипают и не сбрасывают новый scope. Browser activity не выдавать за фиктивный DB запрос. Учитывать курсор над встроенным browser HWND, не только WPF-фоном.
Приёмка: реально медленная загрузка, success/error/cancel, смена A→B, закрытие окна, параллельный DB scope, наведённый курсор на browser child; после main document load курсор обычный, самостоятельное соединение SignalR после load не меняет его. UI остаётся отзывчивым, без перехвата фокуса/DoEvents.

## L49-06 — вернуть поле выбора масштаба в режиме просмотра

По legacy восстановить видимое поле/список масштаба непосредственно в read-only просмотре, а не только в режиме редактирования и не только кнопки +/-.
Сверить legacy presets, percent entry (если поддерживается), режимы вписать/по ширине/реальный размер и фактическую индикацию текущего масштаба. Использовать существующий zoom controller: синхронизировать поле с колесом/кнопками/сменой страницы/варианта и fit modes, не создавать второе состояние масштаба.
Ошибочный ввод не ломает просмотр; без изображения контроль имеет понятное disabled состояние. Проверить главный/отдельный viewer, TIFF/PDF/raster, длинное число/локаль, keyboard/width/DPI, возврат из электронной формы, переключение edit/view. Не менять сохранённые изображение/размер/DPI при масштабировании.

## L49-07 — исправить реальные отказы TIFF, а не только улучшить сообщение

Scope А **расширяется** на необходимые read/decode/render/Wang/stamp-composition transports/contracts/adapters и focused tests перечисленных ниже случаев. Это снимает только прежний запрет imaging/stamp исправлений в L49; Б остаётся WAIT. Не запускать всю fidelity кампанию и не реализовывать архивные replacements/факсы.
Для каждого ImageId из triage: установить фактический doc/source/worker/package, сравнить legacy под тем же пользователем и на тех же байтах, сохранить исходник неизменным, воспроизвести перед исправлением. При отсутствии файла зафиксировать точную зависимость, закончить source/fixture исправления, не писать REAL_PASS.

-11300/11522: WangValues UnsupportedEncoding CodePage0. Проверить legacy значение нулевой codepage, framing/значение поля, реальное кодирование и одинаковость Managed/Native. Не выкидывать annotations и не выбирать произвольную локаль молча.
-11424: WangEnvelope InvalidLength с одинаковыми Expected/Actual196612. Уточнить нарушенный offset/length/count/available bounds и исправить parser либо диагностику по фактическому формату; malformed input по-прежнему отклонять.
-11389/10103: runtime StampResult/BaseFileEvidenceRetainedAfterComposition. Проверить и исправить уже известное сохранение base-file SourceEvidence в составленном кадре EditingWorkerTransport.StampComposition.cs. Собственная регрессия с непустым input evidence и actual compositor: после overlays нельзя присваивать результату доказательство тождества исходному файлу. Сохранить размеры/geometry/stamp identity/pixels и проверки целостности, не отключать stamps для PASS.
-11260/7907/7999: ByteLengthMismatch. Установить source selection, stale metadata, точный файл и поведение legacy; не править реальные DB/файлы и не снимать integrity check. Если это действительный исторический data-contract конфликт — описать конкретное совместимое read-only решение/необходимое решение координатора, продолжить независимые отказы.
-11381/4744: AccessDenied. Проверить path/type/directory-vs-file/учётную запись/права; не выдавать за unsupported codec, не требовать admin и не менять ACL автоматически.

Worker codec diagnostics сейчас пишет '[DocView.Imaging.Contracts.TiffRequestDiagnostics]'. Разложить нужную диагностику на scalar fields (backend/version/stage/format/compression/orientation/codepage/offset/bounds и фактически доступные данные), проверить реальный JSONL. Не выдавать совпавшие Expected/Actual за объяснённый отказ.
Приёмка: case matrix по всем10 ImageId с причиной/статусом; соответствующие backend unit + actual headless IPC и focused display с правильными annotations/stamps, отрицательные malformed/integrity/access cases. Managed default/Native альтернативность сохранить. Реальный неподтверждённый файл не закрывается синтетической fixture.

## Handoff и ограничения

В общий report.md/json legacy-interaction-49 добавить L49-06…09 и отдельные подстатусы L49-02 load/scripts/late-exit. Поле log_diagnostic_coverage с before/after и полнотой фактического JSONL обязательно. Оригинальные журналы не коммитить.
Все остальные правила основного задания сохраняются: protected host blob, WPF C#, SQL2008R2/schemaOFF/cacheOFF, независимые DS, SingleInstance, raw console/local logging, no production writes/deploy/registry/ACL changes, finite own-process supervision, сохранение чужой/local работы. Факсы/close122 paused.
