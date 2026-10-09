# Аудит B01–B18: результат и handoff

**Аудит завершён; исправления продукта не выполнялись.** Пользователь подтвердил режим «Закончить аудит и подготовить задания». В рабочую готовность продукт этим отчётом не объявляется: подготовлены 10 непересекающихся пакетов реализации, а фактическая приёмка в реальном тестовом домене отделена от недостающего кода.

Проверены 18 блоков, все 35 строк сценариев реестра и 11 ContextMode. Проиндексированы 86 конкретных WPF окон/панелей (84 Window + 2 Pane), включая окна вне прежнего визуального whitelist. 80 команд command-map использованы как входной индекс; дополнительно проверены startup/IPC/callbacks, UDP/file watchers, cancel/close/dirty/recovery и composition providers. Это source-аудит и индекс поверхности UI, **не 86 новых GUI-прогонов** и не доказательство всех состояний каждой формы.

## Зафиксированная база

| Источник | Точное значение |
| --- | --- |
| Product source | `0c9df0a4fbce1d2b2d5b133edc0ca259cd100c40` |
| Product tree | `1a48d800df570f753b654fa7ac051e96fd6b88b5` |
| Coordinator task commit | `aa25842a54a1e18d282678d8ab4bee509bb03d27` |
| Общая source/docs база | `b27bde2863f30f850e3ac9930f627838bae7d699` |
| Legacy root | `cda8bc4eb27e7c72189ed40781b1d10cbebf1537` |
| MERGE-VAL-05 report / статус | `aa528f26b9a4281b18533149a00a54c6f2ccb1b4` / ACCEPTED_SCOPED |
| Защищённый DocumentEditingHostService.cs blob | `abf9a00dd0f61be53ee2f8530d805368d6b83e76` |

Legacy submodule pins записаны в [findings.json](findings.json). Product diff относительно указанного source пуст; задачи, реестр, DIV, config/Guard и пользовательские файлы не изменены. Работа выполнена в текущем каталоге по указанию пользователя, без нового worktree. Чужой движущийся ref А не объединялся. SHA публикации этого отчёта определяется commit, содержащим эти файлы; самоссылочный report SHA в содержимое не записывается.

## Находки

P0 — **0**, P1 — **4**, P2 — **15**, P3 — **2**. По доказательствам: **17 SOURCE_CONFIRMED**, **1 RUNTIME_CONFIRMED** (только конструктор), **3 SUSPECTED_UNVERIFIED**. Последние три — незакрытые исторические нестабильности, а не вновь воспроизведённые дефекты текущего source.

Четыре P1: отсутствующий legacy CLI/IPC dispatcher; gated native replacement/copy; отсутствие native full-facts mutation adapter для merge/delete; полная загрузка справочников Save с отказом выше 1024 строк. Безопасные отказы сохраняют данные, но соответствующий workflow не готов. Повторное чтение SQL не является CAS; установленный master не доказывает весь контракт mutation.

| ID | Приоритет | Сценарии | Результат | Доказательство |
| --- | --- | --- | --- | --- |
| BGA-001 | P1 | B01.02 | Legacy launch/IPC dispatch is absent | SOURCE_CONFIRMED |
| BGA-002 | P2 | B06.02, B04.01, B01.02 | Internal message send is limited to Work; Document child lacks the entry | SOURCE_CONFIRMED |
| BGA-003 | P2 | B07.01, B18.01 | Fax UDP/file invalidation has no native desktop consumer | SOURCE_CONFIRMED |
| BGA-004 | P2 | B12.01, B14.01, B15.01, B16.01 | Current editor Mail and crop/subset Print are not composed | SOURCE_CONFIRMED |
| BGA-005 | P1 | B13.01, B12.01 | Native replace/copy and previous printed rendition replacement remain gated | SOURCE_CONFIRMED |
| BGA-006 | P1 | B13.02, B11.01 | Native merge and image/document/eform delete lack full-facts mutation adapter | SOURCE_CONFIRMED |
| BGA-007 | P2 | B13.01 | Selected native Save does not implement remainder replacement | SOURCE_CONFIRMED |
| BGA-008 | P2 | B13.01, B13.02 | Native missing-group completion is not implemented | SOURCE_CONFIRMED |
| BGA-009 | P2 | B14.01 | UNC Download publishing is unavailable | SOURCE_CONFIRMED |
| BGA-010 | P2 | B14.01 | PDF archive release-mark output remains bounded to64MiB/1024pages | SOURCE_CONFIRMED |
| BGA-011 | P2 | B18.01 | Fax properties are incomplete and raw status/date/bool are displayed | SOURCE_CONFIRMED |
| BGA-012 | P3 | B18.01 | Fax Save/Mail stay enabled on empty/no-selection state | RUNTIME_CONFIRMED |
| BGA-013 | P2 | B02.02, B15.01, B17.01, B18.01 | Mails/Fax/SystemFolder/Scaner are not common workspace contexts | SOURCE_CONFIRMED |
| BGA-014 | P2 | B10.02, B11.01, B16.01 | Native PrintDoc/eform-only print preparation is absent | SOURCE_CONFIRMED |
| BGA-015 | P2 | B17.01 | Native scan-file folder uses SystemFolder metadata/format semantics | SOURCE_CONFIRMED |
| BGA-016 | P2 | B13.01, B11.01 | Native post-save OpenForm/SlaveForm callback is a fixed refusal | SOURCE_CONFIRMED |
| BGA-017 | P1 | B13.01 | Native Save materializes entire directories and refuses above1024 choices | SOURCE_CONFIRMED |
| BGA-018 | P2 | B05.04, B02.01 | BUI-F06 remains an unresolved intermittent readiness failure | SUSPECTED_UNVERIFIED |
| BGA-019 | P2 | B01.01, B02.01, B09.01, B10.01 | catalog-worker-startup-read-flakiness remains unrooted | SUSPECTED_UNVERIFIED |
| BGA-020 | P3 | B02.02 | BUI-S04 repeated maximize/restore remains unverified | SUSPECTED_UNVERIFIED |
| BGA-021 | P2 | B18.01, B02.02 | Fax read/unread toggle and batch read mutation are absent from the desktop | SOURCE_CONFIRMED |

Точные members/lines обеих реализаций, reproduction, expected/observed, impact, DIV, файлы и критерии закрытия каждой находки — [findings.json](findings.json). [Backlog](remediation-backlog.md) назначает пакеты и границы; [coverage](coverage.md) перечисляет каждую строку; [UI matrix](ui-matrix.md) различает source и runtime.

## Что действительно запущено

Новый изолированный probe собран против actual pinned WPF/Infrastructure source: build exit 0, 0 ошибок/предупреждений; probe exit 0. Флаг `DocViewSkipPublishedWorkers=true` означает, что native helper pipeline не пересобирался/не принимался этим прогоном. Existing product/test/helper/Guard исходники не менялись.

Probe проверил actual StartupCommandLine: корректный legacy `opendoc` XML остаётся в RemainingArguments без dispatch; actual LegacyNotificationParser принимает UDP `12|7`. Создан, но **не показан**, actual FaxWindow с synthetic empty store и запрещающими Save/Mail callback fixtures: обе кнопки включены без выбранной строки; таблица имеет прямые bindings статуса/даты/bool без converter/format. Formatter карточки автора выдаёт явную business date с секундами при en-US culture. Это constructor/parser evidence, не SQL fax query, не dispatcher runtime и не отправка.

SQL mutations — 0, видимых окон — 0, Save/mail/print/fax delivery — 0. Dispose обеих моделей завершён; supervisor зафиксировал PID/starttime/SessionId и actual exit каждого процесса, OwnExitProven=true, MutexReturned=true, SharedLock=false. Свой уникальный Local mutex освобождён в finally; **STAND_RELEASED** относится только к этим своим процессам.

Private receipts/compiler stdout/stderr остались вне Git. Первые ошибки нового probe (missing System.IO и null ExitCode у прежнего Start-Process wrapper) сохранены; исправлены только новые audit tools. Ранний fixture с неверным XML attribute не используется как доказательство: финальный fixture использует source-valid id/imageid/page. Хеши финальных receipts/сборок:

| Артефакт | SHA256 |
| --- | --- |
| probe.json | `F1EE58AB2D73209FA9C31AB27A31FC75BFD5DD8712C310E0546460F861344216` |
| supervisor.json | `E3896D411B9C82AAA9DC0279E6F85BEF55CFD4A48EB039AEA852BD2BC6E51DDA` |
| inventory.json | `CEC0ECA6AD9858C44D536D031399F5C05A48B7C918163AE0F3ED5DEAA3CA996D` |
| Actual WPF assembly | `FF26A956D07E624F25AA2A2D2A8A593FA8E02A9797B4E10450FC24330DC3D5F2` |
| Actual Infrastructure parser assembly | `842441838F973E80EAC287E26423157C7108C91DF0544746EF40B5FB7BC765C8` |

Воспроизведение: `Collect-AuditInventory.ps1 -EvidenceDirectory <private-directory>`, затем `Collect-UiSurface.ps1 -EvidenceDirectory <same-directory>`; runtime — `Invoke-AuditProbe.ps1 -EvidenceDirectory <private-runtime-directory>` в tools/validation/b01-b18-gap-audit/. Private output может содержать исходные UI подписи и локальные compiler paths, поэтому целиком в Git не переносится. Static surface anchors автоматически ограничены и не заменяют глубокую проверку callback.

Предыдущие 316 tests и native Save/download/physical reopen относятся к прежнему scoped checkpoint; MERGE-VAL-05 содержит свои 22 focused checks и 35 native states. Они здесь **не повторялись и не суммируются** в новую приёмку. Обычный оператор, SQL2008R2 и внешние реальные интеграции этими административными стендовыми результатами не подтверждаются.

## Известные пункты и ограничения

- **BUI-M01 — SOURCE_FIXED_SCOPED.** Author/timestamp local audit card uses explicit business dd.MM.yyyy HH:mm:ss (DIV-138); constructor probe verifies helper under en-US. Full native property DatePicker culture/paired GUI not accepted by this probe.
- **UI-THUMB-EMPTY — KEEP_MERGE_VAL_05_ACCEPTED_SCOPED.** No new reproduction. Exact 0c product acceptance contains targeted native thumbnail evidence; do not reopen from source suspicion.
- **MailHistory release — KEEP_MERGE_VAL_05_ACCEPTED_SCOPED.** Cleanup/subscription release accepted in scoped merge validation. No source or runtime regression found by this read-only audit.
- **ScanNewCurrentDoc/SelectScanner — INACTIVE_LEGACY_OR_ACCEPTED_DIV.** Legacy inactive path is not required active acquisition. Current Menu.Scanner WIA replacement follows DIV-141; BGA-015 concerns GotoScan folder metadata, not that device implementation.
- **UseParametersToSave=false — INACTIVE_LEGACY.** Do not demand production native SQL settings behavior from this disabled branch; active save defaults/preferences remain in scope.
- **Internal Reply/ReplyAll — INACTIVE_LEGACY.** No independent internal reply feature demanded. IPC answer and EWS Reply/Forward remain distinct active contracts.
- **Common logging/error email — SOURCE_IMPLEMENTED_RUNTIME_DELIVERY_DEFERRED.** Microsoft ILogger/Compliance and safe phase/operation/HResult/sharing-vs-ACL diagnostics; legacy Kesco.Log error-email layout source exists. No arbitrary raw exception SQL/path/body/token logged or sent in this audit.
- **Simulator — EXPLICIT_DEMO_ONLY.** Pinned production composition uses native SQL/master when configured and explicit demo modes separately; no confirmed production save fallback to simulator.
- **B00 — FOUNDATION_DEPENDENCY.** Architecture/logging/async ownership baseline retained. A project reference or compiled binary does not prove missing business route.

Все открытые gates, включая environment/contract/ownership:

- **ENV-OPERATOR (OPEN; ENVIRONMENT_ACCEPTANCE)** — Windows ordinary operator, own/acting-for SID and original application SQL roles, server share and NTFS ACL; admin/sysadmin SQL2022 results do not prove these contracts. No grants/DDL executed by this audit.
- **ENV-SQL2008R2 (OPEN; ENVIRONMENT_ACCEPTANCE)** — Target-server execution/compatibility and original procedure/trigger effects; SQL2022 stand is scoped evidence only.
- **ENV-MAIL (USER_DEFERRED; USER_DEFERRED)** — Authorized EWS endpoint/mailbox/recipients and SMTP error-email route in independent real test domain. Code contracts and safe diagnostic structure already exist; actual delivery not tested here.
- **ENV-DEVICES (USER_DEFERRED; USER_DEFERRED)** — Allowed print queue, installed UDC v6/PDF24 profile/version and real scanner; code/producer gaps remain separate BGA findings.
- **ENV-FAX (OPEN; USER_DEFERRED_PLUS_CONTRACT_GATE)** — Authorized server/number for actual send. SqlLegacyFaxSender original status-only result does not supply a verified job identity/reconcile/cancel contract. Installed master procedure alone does not close this gate.
- **ENV-WEB (OPEN; USER_DEFERRED_PLUS_CONTRACT_GATE)** — Real web endpoints and template/version/language/renderer facts. Modern browser implementation exists; isolated LegacyIE remains controlled POC, not an accepted production renderer.
- **ENV-UNC (OPEN; ENVIRONMENT_ACCEPTANCE)** — Owned authorized SMB fixture and independent network-loss/sharing/ACL acceptance. Incoming UNC read exists; UNC Download producer is missing (BGA-009).
- **ENV-DPI (OPEN; UNVERIFIED_RUNTIME_ACCEPTANCE)** — Paired legacy/native visual, resize/clipping/tab/accessibility and real monitor high-DPI acceptance. Existing 35 native states/57-59 metadata views were limited and overlapping.
- **CONTRACT-B13 (OPEN; IMPLEMENTATION_CONTRACT)** — Full-facts/CAS/side effects/commit/unknown outcomes under original server-visible patterns. See BGA-005–008; do not enable unsafe capabilities by removing refusal or adding server schema/procedures.
- **DEP-A19 (HANDOFF_TO_A; OWNERSHIP_DEPENDENCY)** — MessageSettings and global settings UI; current base has startup preference/auto-read consumption but no reachable global settings dialog at Menu.MessageSettings. A owns current B19 task. No moving A HEAD merged or audited.

Не требуется ожидать EWS/оборудование для исправления отсутствующих переносимых producers и desktop wiring. Обычные права/ACL необходимо предъявить отдельно при реальной приёмке; этот audit их не выдаёт себе и не маскирует отказ. Sharing violation — самостоятельная проверка во всех файловых пакетах: owned handles, cancellation/finally release, классификация 32/33 отдельно от ACL 5, без unsafe retry чужого файла.

## Передача координатору

Финальные проверки: JSON counts/required fields, 82 source/legacy member anchors, exact product-pin paths, Markdown links, 43 package ownership entries без пересечений, PowerShell AST без syntax errors. Product diff пуст, защищённый blob сохранён. Build/probe receipts и их хеши проверены; полный suite не запускался. PID birth ticks в findings.json представлены строками для сохранения точного Int64 значения.

Предлагаемый порядок: R01, первый независимый slice R04 (paged Save lookup), R03 и R05; параллельно типизированные producers R02/R06/R07/R08 в назначенных файлах. Единственный R00 подключает общий desktop после готовности каждого контракта. R09 сначала воспроизводит причину, затем отдельное исправление. CONTRACT-B13 и renderer contract требуют доказанной исходной семантики; их нельзя закрыть поднятием лимита/снятием gate. B19/settings переданы А отдельной зависимостью.

[registry-proposals.md](registry-proposals.md) содержит только предложения координатору. Канонические CSV/DIV не правились. После ordinary push назначенной B audit ветки пакет готов к review; никаких product исправлений или новых этапов из этого handoff самостоятельно не начинается.
