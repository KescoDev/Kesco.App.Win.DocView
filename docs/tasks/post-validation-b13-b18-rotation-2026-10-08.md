> Обновление пользователя 08.10.2026: общая блокировка агентов отменена полностью, в том числе в одном сеансе. Не ждать STAND_RELEASED другого агента. Обёртки используют уникальный mutex на запуск; проверяют только собственные процессы/потомков и конечный cleanup. Общие ожидания по имени процесса удалены. Прежний раздел о последовательной передаче стенда ниже — исторический; остальные ограничения данных и ownership сохраняются.
# Completion B13–B18 — активный цикл 08.10.2026

Последнее поручение пользователя: проверить законченный MERGE-VAL-04 и после приёмки создать новые ветки/задания. **Проверка принята как SUCCESS_SCOPED; А и Б ACTIVE в новых ветках.** Это заменяет WAIT/validation-only и старые development assignments. Этапы ещё не закрыты.

| Исполнитель | Ветка | Единый пакет |
| --- | --- | --- |
| А | `codex/agent-a-b15-b18-completion-2026-10-08` | [A-COMPLETE-1518](agent-a-b15-b18-completion-2026-10-08.md) |
| Б | `codex/agent-b-b13-b14-completion-2026-10-08` | [B-COMPLETE-1314](agent-b-b13-b14-completion-2026-10-08.md) |

## Общая база и приёмка

Source/docs base обеих веток — `832a782fad2603dc630c58248a2b74afca669b0f`; tested product `614c81105544afcc5e0be3f496d1f9fed5e5cac0`, tree `8424a63bb255b9d0f075b7df1c7ddfff763a9b6f`. Первый общий completion commit добавляет только задания и координацию поверх этой базы; его exact SHA записан в initial origin refs обеих веток.

Принят [отчёт А на d2ae453](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/d2ae453431c8bedad8150d62881b4a2010020784/docs/audits/merge-validation-2026-10-08/agent-a-merged-validation.md) и [JSON](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/d2ae453431c8bedad8150d62881b4a2010020784/docs/audits/merge-validation-2026-10-08/agent-a-merged-validation.json): COMPLETE/SUCCESS_SCOPED, 148 affected tests, actual desktop recovery, TIFF/PDF/restart/output и feature windows. Координатор проверил source/report/harness diff, не запускал Windows/SQL/GUI независимо. Это не production acceptance и не полный suite. Четыре исходных failures сохранены; причины первого menu observation и конкретного postflight survivor не доказаны. Финальный последовательный прогон прошёл, inventory пуст.

Отчёты и четыре исправленных harness сохраняются **на исходном A SHA**, без копирования в integration: автоматическая проверка отклонила такой перенос. Это не причина повторять успешные проверки. Для нужного сценария прочитать exact script из указанного SHA и брать только свой необходимый reviewed harness diff; чужую старую product branch целиком не merge. У menu copy добавлено bounded readiness; subset copy учитывает подтверждённое CleanupRequired сообщение; отдельные wrappers запускают исходные cases, не ослабляя Guard.

## Получение ветки

Сначала status и сохранность local/untracked; особенно пользовательский DocumentEditingHostService.cs. Не reset/clean/stash чужой работы, не add -A.
```powershell
git status --short
git fetch origin codex/docview-rewrite codex/agent-a-b15-b18-completion-2026-10-08 codex/agent-b-b13-b14-completion-2026-10-08
# Только А, если локальной ветки/каталога ещё нет:
git worktree add -b codex/agent-a-b15-b18-completion-2026-10-08 ../docview-a-completion-1008 origin/codex/agent-a-b15-b18-completion-2026-10-08
# Только Б, если локальной ветки/каталога ещё нет:
git worktree add -b codex/agent-b-b13-b14-completion-2026-10-08 ../docview-b-completion-1008 origin/codex/agent-b-b13-b14-completion-2026-10-08
```
При существующей ветке/каталоге проверить происхождение, не перезаписывать. Каждый выполняет только свою команду, записывает exact HEAD/tree и читает свой START-HERE. Старые refs сохраняются, обычная разработка в них завершена.

## Владение revision 19

| Область | Единственный редактор |
| --- | --- |
| **/DocumentSave/**, **/DocumentArchiveMutations/**, **/DocumentOutput/** во всех слоях; producer/artifact/imaging/worker и связанные tests | Б |
| Program.cs, MainWindow/**, startup/config, csproj/solution/dependencies, сквозная composition, B13 wrappers включая DemoIncomingDesktop/DemoFaxDesktop | Б |
| **/Mail/**, **/Printing/**, **/Acquisition/**, **/Fax/** в Domain/Application/Infrastructure/Persistence/Presentation.Core/Wpf и tests; свои feature factories/windows | А |
| DeliveryCoordinator/DeliveryPorts/DeliveryReceipt, AcquisitionWorkflow/ViewModel, их regression tests | А: временная передача Б для R08 завершена |
| **/Simulation/** feature Mail/Printing/Acquisition/Fax, tools/validation/b15-b18/** и новый tools/validation/completion-a-2026-10-08/** | А |
| Guard/session/owned-process diagnostics; существующие B13/B14 validation tools, новый tools/validation/completion-b-2026-10-08/** | Б |
| docs/features/b13-b14/**, docs/audits/agent-b-b13-b14-completion-* | Б |
| docs/features/b15-b18/**, docs/audits/agent-a-b15-b18-completion-* | А |
| docs/migration-progress.csv, docs/legacy-divergences.md | Б; А публикует точные предложения в своём integration-request |
| AGENTS.md, docs/tasks/**, START-HERE, coordination-state | Координатор |

Нераспределённый shared file read-only до точного запроса/передачи владельцем через feature integration-request. Имена функциональных consumer adapters не меняют владельца: FinishedLocalMailPreparation/PrintPreparation внутри DocumentOutput — Б, SingleFileAcquisitionSaveConsumer внутри DocumentSave — Б. Общий Mail/OwnedFeatureWindow — А.

## Контракты и совместная работа

Исходная API база — DocumentSaveRequest/Source/Coordinator, оригинальный journal/recovery/terminal authority, OutputSelection/Plan, DiskOutputPorts и finished-borrow seams. Сначала читать docs/features/b13-b14/contracts-handoff.md и docs/features/b15-b18/integration-request.md; исторические pending пункты сверять с текущим кодом.

Б сохраняет public compatibility; новый API сначала точный additive contract/semantics в contracts-handoff, затем реализация. А работает через существующие interfaces и свои adapters, не создаёт второй archive/save/artifact store. Одно владение exact held stream, bounded release, durable original intent и отсутствие replay при Unknown обязательны. Email/Print имеют собственные rights/audit; Download не даёт им разрешения. B17/B18/UDC Return сохраняют только через B13, не вставляют image rows сами. Backend/authority не подменяются simulator IDs.

А публикует ранний точный integration-request для native factories/config/dependencies/menu/node/IPC hooks, включая файл, сигнатуру, ownership, disposal, prerequisites и проверки. Б применяет shared wiring один раз при обычном локальном merge **зафиксированного опубликованного нового A SHA** в своей новой ветке. Только после готового A handoff, изучив diff; source checkpoint А до этого возможен только по явно описанному shared contract request. Conflicts решать по смыслу, не массовым ours/theirs. Если А ещё работает, Б публикует свой готовый checkpoint и ждёт лишь final integration, не бросает независимый B13/B14 остаток.

А не меняет ветку Б; Б не пишет ветку А/integration. Б после локального объединения проверяет только затронутые стыки и публикует свою ветку. Integration merge/review делает координатор.

## Стенд, ограничения и завершение

По прямому указанию пользователя 08.10.2026 guard полностью локален RDP-сеансу. Общая очередь А/Б и ожидание межсеансового STAND_RELEASED отменены. Каждый агент независимо запускает builds/tests/GUI/диагностику в своём checkout с отдельными TEMP/evidence и принадлежащими ему synthetic rows/files. Не изменять одни и те же fixture rows/files и не очищать чужие ресурсы. `Local\DocView.AgentAB.StandLease` сериализует прогоны только внутри текущего SessionId. Guard priority438ee53 сохраняется: чужие SessionId исключаются до классификации, unreadable CommandLine своего сеанса вызывает отказ; finite independent supervisor, actual owned tree exit/pipes/lease. После каждого прогона явно вернуть свой mutex в finally и записать локальный release proof; сообщение об освобождении не является разрешением или запретом для другого сеанса. Исходники по-прежнему разделены ownership.

Full-page cache default OFF; полный schema/column scan OFF; полный suite/benchmark не назначен. Сначала закончить доступную логику/UI пакета, затем meaningful affected tests и конечные GUI, исправить найденное и проверить изменённый участок. Не ждать нового задания после Bxx.yy. Повтор теста — только при конкретной изменённой причине; first failure сохранять.

SQL2008R2 server-visible patterns/процедуры/поля/side effects сохраняются. [Установленная master baseline](local-master-stand-baseline-2026-10-08.md) актуальна; не переустанавливать и не менять DDL/options/grants. Системные изменения/доступ вне прежних полномочий оформлять конкретным остатком. На стенде только owned synthetic rows/files/получатели; никакой проверки на чужих документах или реальных адресатах/номерах. Доступ к production/native implementation не равен разрешению внешнего действия. IE остаётся прежним controlled POC, реальные формы не объявлять работающими.

Оба handoff: exact source/tree/binary/tool hashes (Git blob и checkout SHA256/line endings отдельно), по каждому Bxx.yy source rule→code→connected UI→tests→остаток; PASS/FAIL/BLOCKED/OUT_OF_SCOPE, внешние gates с точным недостающим доступом/контрактом и следующим действием. Implemented/SimulatorVerified/StandVerified/ProductionVerified раздельно. Raw content/screenshots/TRX/private credentials не коммитить, safe summaries только. Б обновляет единый registry по своим фактам и проверенным предложениям А; устаревшие missing-master/recovery blocker формулировки устранить, не закрывая другие gates.

Обычный push только своей новой ветки без force/reset/rebase/main/submodule/tag mutations; при новом coordinator commit fetch/review/обычный merge. После одного полного пакета и handoff ждать review.
