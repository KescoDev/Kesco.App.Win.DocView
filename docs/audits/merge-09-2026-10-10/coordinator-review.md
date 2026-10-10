# Workflow superseded — revision37

10.10.2026 14:12 МСК пользователь отменил merge-first/validation и поручил закончить оба пакета в своих ветках. Findings ниже сохраняются; full completion/merge acceptance не выдана. Уже опубликованный460b4ac frozen в истории, не база продолжения. [Действующий план](../../tasks/non-fax-completion-r2-plan-2026-10-10.md). MERGE-ONLY-09 отменён.

---

# Coordinator review / merge09 — 10.10.2026

**ACCEPTED_SCOPED_FOR_MERGE; merged validation pending.** Это приёмка изменений, не утверждение «весь non-fax функционал/UI закончен». Новых блокирующих дефектов в просмотренных product patches не обнаружено. Существующие открытые P1/P2 и визуальные/внешние gates сохраняются.

| Pin | Commit |
| --- | --- |
| Integration base | 2da3bcfaf523a4a2d0164d3039e7df5c953b3161 |
| А final report | b20e888313a3c09be861cbb5cc4f93e30cd053fb |
| А reported product | 61934475dd3836a35d1731d73b42c8527730825b |
| Б final report | f24dbdb71aebec4563441ee7f72b962b7a86a8da |
| Б reported product | 0dd9fa36b71df3cb628194d97d25322b6ac6f60c |
| Product merge | 460b4ac12fec98a6f0fc8cff0b7ee1e1ec4c323d |
| Merge tree | 3e392fcabbaba434f08eb3dc5f3e79bfb41d4f02 |

## Независимая source/Git проверка

Полные recursive trees без truncation: А49changed files /15src, Б376changed files /38src; **425 суммарно,53src,0overlap**, удалений0. B compare endpoint показывает только первые300file entries, поэтому полнота взята из recursive tree, а product patch отдельно из compare его exact product. Source subtrees обоих report heads совпадают с заявленными tested product pins. A changes не затрагивают147B-owned paths; B38src все в whitelist. Frozen fax paths, protected host, legacy/submodules не изменены. Main остаётся нетронутым.

Merge tree — точное объединение blobs/modes/types, **3078leaf entries** сверены. Все425changes включены; опубликованные metadata/hand-off proposals сохранены. Raw screenshots/binary bundles не добавлялись. History сохранена тремя родителями; force/reset/rebase не использованы.

Просмотрены изменения native Save/Copy capture, общего output capture и Program consumers, AbortIssue journal/recovery/validation и regressions, scanner target composition, Help read adapter, profile reset, geometry/window-local zoom. B changes — explicit visual helpers/wrappers,48non-fax caption entries и layout, без изменений обработчиков/command/default/closing semantics в просмотренных patches. Совместимые existing constructors/API сохранены. Legacy SQL/device/production parity за рамками этой проверки.

## Evidence агентов и границы его приёмки

А сообщает100unique affected tests PASS,10Save cases,7Copy,12actual handler/view checks,3cold-worker checks. GUI follow-up на том же product сообщает14checks PASS с исправленным owned UIA/ancestor runner; исторический foreground failure в report.json — сохранённый snapshot, не текущий unresolved gate. Cause original native intermittent symptom не установлен.

Б сообщает23core+4supplemental successful owned invocations и105file source-contract audit PASS. Это **не255успешных keyboard tests**: среди255records9Combo Escape failures,134fallback records,112native records.267из426final screenshots просмотрены Б,159capture-only; legacy reference source-only, native96;125/150/200BLOCKED_ENV. Web close fatal — реальный отдельный product defect, не environment.

Координатор Windows/GUI/SQL не запускал; private PNG/TRX originals здесь не открывал. Source review и проверка опубликованного evidence не подменяют независимую runtime/visual acceptance. Новая общая WPF/Core/worker сборка ещё должна быть проверена А.

## Известные открытые вопросы — отдельно от merge defects

| ID / приоритет | Статус после merge |
| --- | --- |
| LOGIC09-P1-REMAINDER | IMPLEMENTATION_OPEN: native retention/review/restart/cleanup owner; ранний refusal сохранён |
| LOGIC09-P2-STAMP | IMPLEMENTATION_OPEN: crop-to-stamp administrative maintenance |
| LOGIC09-P2-SCAN-IMAGELESS | IMPLEMENTATION_OPEN: target без фиктивного image ID |
| LOGIC09-P2-UI-HANDOFF |7unapplied menu/F1/selection constructor/composition patches остаются proposals; actual UI registration не включена |
| H02 / P2 | PRE_EXISTING_PRODUCT_DEFECT: Esc закрывает окно при открытом Combo; old handlers сохранены |
| H03 / P1 | PRE_EXISTING_PRODUCT_DEFECT: synchronous WebSelectionWindow.OnClosing вызывает Close reentrantly; exact base уже содержит тот же finally. B меняет лишь font/background/button styling |
| H01/H04/H05 | Print chooser style proposal, demo-root seam, DPI/keyboard/accessibility/localization gaps остаются |
| UI09-RECOVERY-BUTTON / P2 | DocumentArchiveReviewWindow recover action остаётся bare Button без нового ActionButton helper; visual follow-up, не новый functional regression |
| ADR0007 / HTML | DECISION_REQUIRED / specific source gate сохраняются, overwrite disabled |
| Domain/devices/publication | USER_DEFERRED, production/B20 не закрыты |
| Факсы / C08-I1 | USER_DEFERRED_FAX_UNTIL_NON_FAX_COMPLETE; никаких работ/targeted proofs |

H03 подтверждён исходной базой: в WebSelectionWindow.OnClosing finally уже было allowClose=true;Close(); при синхронном завершении disposal. H02 PreviewKeyDown/Close код также не затронут B styling. Поэтому их не выдаём за новые merge regressions и не маскируем общей формулировкой PASS. Завершение всей задачи09 агентами не принято; принят безопасный доступный diff для объединения.

## Следующее назначение

А — [MERGE-ONLY-09](../../tasks/agent-a-merge-only-09-validation-2026-10-10.md) в codex/docview-rewrite: affected common build/tests/views, causal merge corrections only. Б WAIT_MERGE_ONLY_09. Unapplied proposals и старые functional defects не исправлять внутри этой проверки. Только после её handoff — следующий coordinator review/отдельная функциональная задача.
