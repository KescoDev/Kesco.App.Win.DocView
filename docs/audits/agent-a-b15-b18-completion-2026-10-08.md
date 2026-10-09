# A-COMPLETE-1518 — независимый код завершён

**Status: COMPLETE_INDEPENDENT. ProductionAccepted: false.** По последнему уточнению пользователя завершён независимый пакет А; connected native B15–B18 и внешние системы не объявляются принятыми. Проверенный source **`e1e2b2faa1174ce284f2f2f045b46ab362afad4b`**, tree **`3fda77f4cae16b6e5113354b1f2634a79e1c1e86`**. Ветка `codex/agent-a-b15-b18-completion-2026-10-08`. Этот раздел заменяет прежний статус и список остатков checkpoint ниже.

## Что завершено

К предыдущему EWS/print/fax/wsid пакету добавлены WIA scanner adapter в отдельном STA-процессе, переносимый chooser ViewModel и настоящее WPF-окно/factory, упорядоченная TIFF-пачка с удержанием до завершения review/import, cancel/drain и повторная очистка незавершённого capture. WIA реально обнаружен и опрошен без запуска сканирования. DPI по умолчанию остаётся настройкой устройства; duplex требует чётного предела страниц и не принимает одиночную сторону как полную пару.

UDC теперь имеет оригинальный `UdcPrintCapture`, сверку выбранного archive document/image/form, уникальное legacy-compatible имя actual spooler job, native submit/status/cancel и `UdcPendingJob` из настоящего JobId. `UdcCallbackInspector` сверяет v6 profile/callback, исходный завершённый job, путь и held native TIFF/pages; сохраняет исходный intent/version для Return. Отсутствующий job не признаётся завершённым. Shared persistence/callback/B13 wiring остаются за Б.

PDF24 выделен в реальный optional Reader adapter с pinned executable, готовым Print PDF, конечным process/job lifetime и исходом Unknown без автоматической повторной печати. Ошибочный первоначальный `-shellPrint` устранён: по официальному контракту он делегирует Windows file association. Используется `/newWindow /printTo`; copies > 1 отклоняются, а включение требует проверки геометрии и отдельного process ownership конкретной установленной версии. Ни Reader, ни профиль, ни драйвер не устанавливались автоматически.

UNC исправления подтверждены на ранее разрешённом SMB-стенде: обычный SourceChanged/Busy больше не делает worker непригодным; нормальное закрытие посылает close и ожидает exit. Проверены 106 файлов, paging 100+6, настоящие PNG/JPEG/TIFF/PDF байты и remote read holds, запрет записи при удержании, locked writer/refusal/reuse, stale replacement, watcher и хэши исходников. Corrupted TIFF здесь проверяется только как перечисляемый файл; его семантический отказ/atomic mixed import остаётся проверкой native B13 decoder, не приписывается byte-copy тесту.

## Итоговая проверка точного source

- Focused format + verify: PASS; только изменённые C# paths. UTF-8 без BOM / CRLF; `git diff --check` PASS.
- Release GuiProof/WPF dependencies, Supervisor, IncomingHost: **0 ошибок, 0 предупреждений**. `DocViewSkipPublishedWorkers=true` для proof; full suite/schema/column scan не выполнялись.
- Exact namespace filter Mail./Printing./Acquisition./Fax. + SqlClientWorkstationTests: **124 passed, 0 failed, 0 skipped**. Новые cases: scanner selection invalidation, original order/default DPI, close cancellation/review drain, failed transfer/no review, retryable cleanup, duplex/page limits, UDC target/form/job/profile checks, PDF24 admission/no silent ignored copies. Это итоговый счёт, не сумма с перекрывающимися 113/123 runs.
- `-CompletionDevices`: PASS, actual WIA discovery **0 scanners**, UDC v6 registration=false, PDF24 queue count=0; реальное окно выбора и отказ без selection; 1 normal closed window, без capture/print.
- `-CompletionNetwork`: PASS, настоящий UNC helper и synthetic owned child каталога с установленным marker. Никаких изменений существующих archive файлов/ACL/share/firewall. Новые собственные fixture файлы удалены после hash assertions.
- `-CompletionNative`: PASS, настоящий isolated XPS render и независимый reopen/pixels/order/fit/DPI/page PrintTickets, invalidation preview; 1 normal closed window, без spooler submission.
- `-ReviewFixes`: PASS, Unknown/recovery/no replay и correction/reprint/fax guards; 3 normal closed windows. Endpoint effects synthetic, не EWS/печать/телефония.
- Каждый из четырёх exact-source runs: actual exit 0, forced cleanup=false, MutexReturned=true, Reusable=true, RelevantInventory empty. Guard438ee53 не менялся; локальный guard явно освобождён.

Private evidence: `%TEMP%\docview-a-independent-e1e2b2f-tests` и `%TEMP%\docview-a-e1e2b2f-{devices,network,render,review}`. JSON содержит exact commands/filter, test names, source/tool/binary hashes и безопасные receipts. Pre-commit discovery/network/render runs отдельно хранятся в `docview-a-independent-*-final`: их wrapper HEAD был старым при dirty source, поэтому они **не** выдаются за проверку final SHA. Финальные runs заново собраны из committed source и содержат `e1e2b2f` в lease evidence.

Первый UNC failure сохранён в `%TEMP%\docview-a-completion-network-01`: после SourceChanged следующий Find возвращал Unavailable, потому что ожидаемый отказ завершал worker. Исправление отделяет SourceChanged/Busy от protocol failure; network-02 и финальный locked/stale/reuse regression PASS. Предыдущие XPS first failures и checkpoint results сохранены ниже и в JSON как исторические; ни один failed receipt не удалён. Сами SQL wsid smoke и 62 guard tests повторно не запускались: соответствующий код не менялся, их prior evidence не считается новым запуском.

## Передача и оставшиеся блокеры

Точные final signatures, порядок владения, B integration/registry/DIV запросы и по одной acceptance проверке на каждый gate: [independent-completion-blockers](../features/b15-b18/independent-completion-blockers.md). Общая [матрица 5/6/5/5](../features/b15-b18/completion-2026-10-08.md) обновлена. Б должен merge этот exact A source, а не ранний checkpoint.

1. **Б: shared wiring/native B13/B14** — меню/nodes/SendDocs, worker entry/deployment, actual Email/Print producer/audit/held bytes, scanner review, incoming/fax save/recovery/association, durable UDC capture/callback/Return. Последнее состояние чужой ветки здесь не считается проверенным; это необходимые integration acceptance проверки после merge.
2. **EWS** — разрешённый endpoint/mailbox/folders/Windows identity/send-as и конкретные тестовые адресаты.
3. **Устройства** — разрешённый физический принтер; WIA scanner (обнаружено 0); UDC v6/profile и наблюдаемое подтверждение completion; PDF24 Reader/hash/queue с проверенной геометрией и process lifetime. Без этого hardware smoke не выполнен.
4. **Electronic forms** — достоверный renderer/template/language/version/rights контракт; unavailable остаётся явным, IE POC не включён.
5. **Fax** — configured FaxPath/operator policy, фактический sp_SendFax server/status contract и разрешённый тестовый номер; B13 association/EWS binding. Наличие шести master procedures этого не доказывает.
6. **Приёмка прав SQL** — native save/read-back под предполагаемым обычным оператором. Исторический SQL smoke выполнялся под sysadmin; grants/options/DDL не менялись.

Пользовательский `DocumentEditingHostService.cs` сохранён вне commits, SHA256 `3EBE6FE72D69E16CE8ACE151578C25E84B334C952D39A038AB8C54FDDE48A9AA`. Чужие ветки/процессы не изменены. Cache default OFF; общая межсеансовая очередь отменена.

---

## Исторический checkpoint df1b420 (не текущий список остатков)

Status: IMPLEMENTED_SCOPED / PRODUCTION_NOT_ACCEPTED. Available independent source package is published for B integration; B15–B18 as whole stages are not Completed. Exact source: `df1b4208bfa6db8d370825fbb60d6e7d38076105`, tree `6839485637fa15eaa26f4fdac916ab9f290c9054`. Branch: codex/agent-a-b15-b18-completion-2026-10-08. Per-item 5/6/5/5 matrix: [completion](../features/b15-b18/completion-2026-10-08.md). Exact factories, lifetime, worker entries and producer contracts: [integration request](../features/b15-b18/integration-request.md).

## Delivered

Native EWS SOAP adapter with bounded prepared streams, one send/save-copy, UID reconciliation, guarded reply/forward, lazy attachment download and owned streaming subscription; print process/STA adapter with real XPS pixel pipeline, per-page orientation tickets, driver DPI, shared layout and preview invalidation; UNC incoming worker with remote source hold/private local copy and bounded watcher lifecycle; exact legacy fax sender RPC and gated resend marker. Producer/shared shell integration remains B-owned.

By direct user exception, A also fixed DataAccess workstation initialization: original TestConnection algorithm, async SQL probe, legacy interface/gateway selection, established TCP/1433 fallback, WorkstationID=client IPv4. No invented configuration variable, constant loopback or server change. All three SQL execution paths use it; failed probe/no address preserves the legacy fallback. B should merge this resolver, not duplicate it.

By the user's latest instruction, the shared cross-session stand slot is cancelled. Local guard admission/release is independent per RDP session; no A/B STAND_RELEASED handshake. Each agent owns its checkout, processes, TEMP/evidence and fixtures. Source ownership remains in force. Guard438ee53 is byte-for-byte unchanged. A wrapper now releases its acquired mutex in nested finally even if process cleanup fails; evidence I/O occurs after release/disposal.

## Verification

- Scoped `dotnet format` followed by `--verify-no-changes --no-restore --include <changed A C# files and explicitly assigned DataAccess files>`: PASS.
- Release test-project build and exact namespace filter from tools/validation/completion-a-2026-10-08/README.md: **113 passed, 0 failed, 0 skipped**. Six workstation selection/serialization cases included. Initial broad prefix run: 120 passed, four unrelated MailingList SQL tests skipped by their DOCVIEW_TEST_SQL opt-in; seven unrelated non-stand tests also disappear with the corrected namespace filter. No skipped test is counted as verification.
- `dotnet run --project tools/validation/completion-a-2026-10-08/SqlWorkstationProof/DocView.SqlWorkstationProof.csproj -c Release`: PASS. Actual HOST_NAME is an active local IPv4, master.sp_GetIP succeeds. Read-only; no DDL/options/grants.
- GuiProof Release build with `-p:DocViewSkipPublishedWorkers=true -m:1 -nr:false`, Supervisor and IncomingHost builds: PASS. Last full dependency build has five CS1591 warnings for the new diagnostic enum members; no build errors.
- Guarded `Invoke-DocViewB15B18Proof.ps1 -CompletionNative`: PASS on exact source. Real isolated XPS prepare/reopen, raster pixel order, fit whitespace, captured DPI, page dimensions **and persisted per-page orientation PrintTickets**, actual print UI preview invalidation. No spooler submission.
- Same guarded wrapper `-ReviewFixes`: PASS on exact source. Incoming Unknown/recovery/no replay, print invalid input/correction/reconciliation/reprint, fax invalid input/correction/Unknown/no redial. Four actual windows across both runs closed normally; both owned process trees exited, no forced cleanup.
- `Test-GuardSessionScope.ps1`: **62 passed**, isolated CIM fixtures. Foreign unreadable runner ignored, own-session unreadable runner refused.
- Read-only session capability inventory: 0 Image-class devices, UDC v6 COM registration absent, 0 PDF24 printer drivers. Existing Microsoft/OneNote printers were not submitted jobs or reconfigured.

Private evidence in current user's TEMP: docview-a-completion-tests-final, docview-a-wsid-proof-01.log, docview-a-completion-native-exact, docview-a-completion-review-exact, docview-a-device-capabilities.json. JSON companion contains binary hashes and scope summaries, not raw logs/documents/addresses. First failures remain in private build logs and native-01/02/03 evidence. First build fixed an extra EWS parenthesis; WPF build fixed DocumentPage ambiguity and PrintTicketLevel namespace. Native XPS initially failed RenderTicketCount because the chosen Write overload did not produce the required page-ticket callbacks; supplying the document ticket in the callback and using Write(paginator) fixed it. Both render assertions and persisted-ticket assertions subsequently passed. Framework event reference: https://learn.microsoft.com/en-us/dotnet/api/system.windows.xps.xpsdocumentwriter.writingprintticketrequired .

## Open implementation / external gates

B must integrate exact A source and the [listed contracts](../features/b15-b18/integration-request.md): finished Email/Print preparation and holds, original audit/physical marks, worker startup/deployment, menu/SendDocs/Mails routing, native B13 incoming/fax save/requisites/association/recovery, persisted original correlations. A's fake producer/GUI proofs do not establish those connected paths. Registry/DIV remain B-owned; reply/forward and fax resend activation are gated on B's documented decisions.

EWS requires configured authorized mailbox/folders/Windows identity and dedicated recipients for real auth/send/subscription smoke. Physical printer needs a permitted queue. Actual UDC job/callback matching and PDF24 adapter still require established installed contracts; profile inspection alone is not acceptance. Electronic form renderer and scanner replacement API/spec are not established. Actual UNC worker runtime needs an authorized synthetic share/root; only its build, local-provider/VM lifecycle tests and protocol/source review are established here. No share, ACL or firewall was created. Native fax telephony requires actual procedure/server configuration and approved test number; status-only sp_SendFax output stays Unknown, without retry or guessed cancellation. Synthetic native fax row mutations and connected archive save were not run in A's scope.

## Local cleanup and preservation

Session 3: exact-source GUI receipts have MutexReturned=true, Reusable=true, empty RelevantInventory; all four feature windows closed and both processes exited normally. This is a local release proof, not ownership of another session. No foreign process was terminated. Full-page cache remains default OFF; schema/column scans and full suites were not run. Changed text normalized to UTF-8 without BOM / CRLF. The user's untracked root DocumentEditingHostService.cs remains untouched, SHA256 3EBE6FE72D69E16CE8ACE151578C25E84B334C952D39A038AB8C54FDDE48A9AA, excluded from commits.
