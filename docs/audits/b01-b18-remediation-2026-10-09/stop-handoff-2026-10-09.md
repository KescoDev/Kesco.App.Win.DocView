# Б — отчёт при остановке пользователем, 09.10.2026

Работа по **B-B01-B18-REMEDIATE-01 остановлена по прямому указанию пользователя** 09.10.2026 около 19:13 МСК. Задание **не выполнено полностью** и не передаётся как завершённое для acceptance. Реализация и новые прогоны после этого указания не продолжаются. Этот документ имеет приоритет над прежними фразами «continue/in progress» в рабочих checkpoint-отчётах.

Ветка: `codex/agent-b-b01-b18-gap-audit-2026-10-09`. Исходное задание: `84e57208b21db48de9a852f0d91bf5bf59939c67`. Неизменённый исходный аудит: `e3bfce70ab8c48a91ce42d3784cf5acfb919ba3d`. Подробные результаты, физические receipts, первые неуспешные прогоны и ограничения сохранены в [report.md](report.md), статусы всех 21 находок — в [closure.json](closure.json).

## Что успел завершить в проверенной области

**11 находок FIXED_SCOPED**, без заявления полной native/production-приёмки:

| Пакет | Находки | Результат и commit |
| --- | --- | --- |
| R04a | BGA-017 | Native Save использует страницы Type/Person и ленивый Storage, без eager enumeration/первой строки по умолчанию; selected IDs за пределами 1024 сохраняются. `b49acf19c5541a1eb195d1ca48516b4c11235857`. |
| R02/R00 | BGA-002 | Внутренние сообщения из Work/Catalog/Document и отдельного окна, captured origin/IDs, отдельный dispatcher, без подмены EWS. `31253afc9295c4acbe166ccaec5ec66351b5f02d`. |
| R03/scanner | BGA-003/011/012/015/021 | Fax UDP12/file invalidation, исходные свойства/подписи, selection/busy capabilities, batch read/unread исходным единичным UPDATE; Scanner сохраняет исходные форматы и metadata. `915da5652f7846333825f29e6f47e728b9e233e1`. |
| R05 | BGA-009/010 | UNC Download с собственным helper, различением sharing violation/ACL, Unknown/no replay и identity reconciliation; PDF mark через bounded incremental append вместо eager 64MiB/1024-page ограничения. `3b0255ea010d3ebb2f684b5243524f0b6155ae85`. |
| R06/R00 | BGA-004 | Mail/Print текущего редактируемого документа используют фактический finished artifact, subset/crop/order/annotations, независимые права, исходные audits и owned cleanup. `f515c9712ae251bf8f705cab3bd146c615f5ceab`. |
| R07 | BGA-013 | Общие tree/menu entry points открывают независимые Fax/Scaner/SystemFolder навигаторы, source-backed discovery/ACL, lazy subfolders и отдельные профили списков. OpenFile подключён к точному выбранному файлу без импорта. `d79e2c32eb3ff3e462c679c41f171379f634a5b0`. Mails зарезервирован: в pinned legacy нет активного producer. |

Проверки проводились по отдельным пакетам; число тестов между строками не суммируется как уникальный полный suite:

| Пакет | Focused cases | Доступные реальные проверки |
| --- | --- | --- |
| R04a | 42 + 17 связанных регрессий; 0 ошибок/пропусков | 8 проверок реального Save HWND с синтетическими directory/provider ports. |
| R01, частичный | 73; 0 ошибок/пропусков | 10 проверок настоящего Windows IPC/peer authentication/owned clients, consumer синтетический. |
| R03/scanner | 50; 0 ошибок/пропусков | 10 Fax HWND + 9 local/SMB scanner checks; SQL business ports синтетические. |
| R02 | 57; 0 ошибок/пропусков | 15 проверок настоящих Main/child/message windows, без native SQL dispatch. |
| R05 | 148 уникальных случаев в двух указанных прогонах; 0 ошибок/пропусков | 16 SMB + 12 Download HWND + 27 actual imaging-worker checks, включая PDF 71.5MB и 1025 страниц. |
| R06 | 70; 0 ошибок/пропусков | 34 actual HWND/imaging-worker assertions; business audit/EWS/printer ports явно fake. |
| R07 | 59; 0 ошибок/пропусков | 35 actual tree/menu/navigation/Fax/Incoming/SMB assertions; SQL authority синтетическая. |

Эти receipts относятся к своим pinned checkpoints и binary hashes, **не доказывают GUI/regression-приёмку последнего незавершённого R08 commit**. Обычный оператор SQL2008R2, настоящий домен и реальные внешние устройства/сервисы не объявлялись проверенными.

## Что не успел

**10 находок остаются PARTIAL**:

| Находки | Остаток |
| --- | --- |
| BGA-001 / R01 | Typed bounded parser, authenticated IPC, readiness/duplicate/shutdown и message/file consumers есть. Native requested-page HWND proof, callback response и source-backed replicate/tray/console завершены не полностью. Print consumer требует раздельной проверки исходного IPC no-op и активного UI printing. |
| BGA-005/006 / R04b | Native replace/copy/previous printed rendition replacement, merge и image/document/eform delete: adapter, full-facts admission, исходная SQL matrix и fault/recovery acceptance не завершены. Существующие gates не сняты. Это недоделанная реализация/contract proof, а не общий «нет домена». |
| BGA-007/008 / R04b | Native remainder replacement и required missing-group continuation не закрыты; stand/synthetic paths не являются native acceptance. |
| BGA-014 / R08 | Electronic-form-only print producer ещё не реализован. Изучены исходные `fn_ПечатныеФормы(@DocID)` и ветвление HTML/Report2005, но portable producer, renderer handoff и negative cases не завершены. Нельзя подставлять выдуманный SelectedImage/renderer endpoint/version/language или объявлять legacy IE POC production renderer. |
| BGA-016 / R08 | Сохранён незавершённый captured-ID post-save form handoff, описанный ниже. Не закрыт без тестов и фактического owned-window/browser lifecycle proof. |
| BGA-018/019/020 / R09 | Новые cold actual-worker/native-window reproduction прогоны не выполнены; F06, catalog worker startup и repeated maximize/restore/DPI остаются неподтверждёнными. NOT_REPRODUCED не заявлен, прежние failures не удалены. |

### Последний незавершённый код R08

Отдельный **WIP, build-only** commit `f17d0f21c2d930f07b58661a10eb04a07a364984`, tree `760d9382a1dd85938f270b4f52e89d2f3dd0be99` сохраняет четыре изменённых файла:

- `src/DocView.Presentation.Core/ElectronicForms/CommittedSaveFormHandoff.cs`;
- `src/DocView.Presentation.Wpf/MainWindow/MainWindow.ElectronicForms.cs`;
- `src/DocView.Presentation.Wpf/DocumentWindow/DocumentWindow.Actions.cs`;
- `src/DocView.Presentation.Wpf/Program.cs`.

Фиксируется committed DocumentId в отдельном DocumentNode scope; обычная/child форма передаются существующему workflow в отдельное owned feature window. Главный preview не заимствуется. Program заменяет фиксированный CapabilityUnavailable callback на этот handoff. Existing-form selection направляется в отдельный captured document viewer. Никаких новых SQL writes, повторного Save или выдуманного renderer эта заготовка не добавляет.

До остановки WPF build завершился с **0 warnings / 0 errors** (`--no-restore --disable-build-servers -m:1 -nr:false -p:UseSharedCompilation=false -p:DocViewSkipPublishedWorkers=true`, 37.33s). **Новых focused tests/GUI/browser checks для этого кода нет**. Commit сохранён для review/возобновления, не как validated production candidate. Требуют проверки/доработки: fresh authority/content при reuse уже открытого child viewer (сейчас join initial loading не является свежим перечитыванием), ошибка реального form initialization после регистрации window ownership, отмена/revoke/parent close, неизменность committed receipt и отсутствие Save replay. После возобновления закрывать эти пункты до FIXED_SCOPED.

## Новые общие требования ещё не подключены

Подтверждаю ознакомление с **DB-CONNECTIONS-LEGACY-01, DB-CONNECTIONS-SOURCE-02, LOG-SQL-NOTIFY-01, STARTUP-SPLASH-01**. Последний проверенный опубликованный A ref — `f32e6d4` после explicit fetch 09.10.2026; resolver/admission/presenter implementation handoff в нём не найден. Moving A ref не объединялся.

- **СУБД из реестра: не исправлено и не проверено в product composition.** Требуется единый A resolver: отдельные DS_user/DS_doc/DS_person/DS_buh, same-name HKCU\\SOFTWARE\\Kesco first, environment только при отсутствии раздела/значения, без fallback для invalid/empty/access-denied/SQL failure. Затем Б подключает consumers по ролям и проверяет routing. Старый DOCVIEW_SQL_* helper не считается соответствием требованиям. Registry/env значения и credentials не публиковались, не перезаписывались.
- **Новые логи/SQL-уведомления: не реализованы полностью.** A common policy/admission/UI и B SQL error boundary/publication/shared wiring ещё нужны. Default DisableAnonymization=true, retention<=3 дня, per-date/run files, ShowNotifications=true и единый 30s admission перед логом и popup не заявлены выполненными. Исторические R06 redacted logs не доказывают новый контракт; credentials должны оставаться защищёнными.
- **Legacy splash: не подключён.** A asset/presenter/lifecycle contract и B Program/Main-ready/IPC error/cancel/shutdown wiring остаются открытыми. Asset/package/first-paint→ready→close acceptance и hashes не получены; наличие задания не является реализацией.

Публикация A handoff сама по себе не закроет B wiring; это ещё работа Б. Общая блокировка стенда или ожидание STAND_RELEASED другого агента не вводились.

## Внешние проверки и сохранённые границы

По ранее согласованному USER_DEFERRED настоящие EWS mailbox/endpoint/send-as, принтер/UDC/fax/scanner drivers и production электронные формы проверяются позже в разрешённом реальном тестовом домене, с логами. Это отдельная фактическая приёмка; она не оправдывает перечисленный недоделанный независимый код R04b/R08/R09.

Последний GUI supervisor R07 подтверждает Success/OwnExitProven/MutexReturned; при остановке повторно проверены его PID + birth + SessionId — **0 прежних owned процессов работают**. После него в этой части работы запускалась только завершившаяся сборка. **STAND_RELEASED**, чужие процессы не завершались.

Protected `DocumentEditingHostService.cs` остаётся blob `abf9a00dd0f61be53ee2f8530d805368d6b83e76`. Пользовательский untracked `experiments/` сохранён и не включён в публикацию. Legacy, исходный audit, coordinator-owned назначения не менялись. SQL DDL/options/grants/reinstall и новые column writes не выполнялись; lookup SQL text не менялся. Push обычный, только в свою ветку. Acceptance/review координатора этим отчётом не подменяется.
