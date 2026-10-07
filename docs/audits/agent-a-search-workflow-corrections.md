# A-DEV-06 — исправления A06-R1/R2, 07.10.2026

**SOURCE CORRECTED / SCOPED VERIFIED / CONNECTED SYNTHETIC GUI VERIFIED / REVIEW PENDING.**
Задание: [review followup](../tasks/agent-a-search-workflow-review-followup.md),
coordinator `edd4c06`, ownership revision8. Это продолжение текущего пакета.
Итоговый source/test SHA: `000c684eac015361b30826c38c152dfcedf0408f`.
Текущий собственный GUI tool SHA: `6f7c45040270a7ed27e7350db261b48f1bae26ce`.
Report SHA определяется commit этого пути; self-hash не используется.

## Исправления

- R1: MainWindow.OpenSharedMembershipAsync и аналогичный A-owned caller
  SharedAccess используют OwnedWindowLifetime. После faulted Show/close release
  освобождает только захваченный view, сохраняет refresh intent и восстанавливает
  UI. Cleanup failure наблюдается; reconciliation — только чтение, без повторения
  write. Inline error/refused refresh также сохраняет требование обновления.
- R2: MainWindow и альтернативный FoundSearchWindow удерживают один наблюдаемый
  lifetime DocumentWorkWindow. Обычное закрытие и owner shutdown присоединяются
  к actual Closed + drain; повторный независимый Dispose/async-void Closed handler
  удалён. Captured references освобождаются независимо от результата. Ошибка
  передаётся безопасному UI/логированию типа; Main shutdown сохраняет failed exit.
- FolderName child: ранняя синхронная подписка Closed установлена до Show.
  OwnedChildWindowClosure ждёт один Finish, пропускает повторный Close уже
  закрытого окна и один раз reconciles captured editor после actual Closed,
  включая faulted Finish. DocumentWorkViewModel освобождает editor и сохраняет
  uncertain refresh в finally. B-owned FolderNameWindow и его контракт не менялись.
- Аудит аналогичных A-owned callers: Found button actions наблюдают faulting
  lookup completion; Main lookup освобождает свой slot через существующий finally.
  SourceSearchWindow остаётся B-reserved, FoundSearchWindow не является текущим
  Main entry; его GUI-доступность этой проверкой не заявляется.

## Проверки и ограничения

Focused format и verify-no-changes — exit0. Итоговая Release сборка —
0 warnings / 0 errors; schema/column verification не запускалась.
Scoped regression **47/47 PASS / 0 FAIL / 0 SKIP**, native exit0:
OwnedWindowLifetimeTests, SearchWorkflowShutdownTests, DocumentWorkTests,
SharedFolderCoordinationTests, SourceLookupLifetimeTests. Новых owner regressions
11: синхронный/асинхронный fault; identity-safe release; sticky refresh; один
user/owner outcome; actual Closed/drain; все порядки child Finish/Closed и
reconciliation после ошибки. Tests используют ту же переносимую координацию,
которую вызывают реальные WPF adapters. Fault injection — deterministic tests,
не GUI-воспроизведение отказа cleanup.

Private final TRX:
`%TEMP%/docview-a06-r1r2-final-focused-1e87137b24694cc9982d2e2951913834/a06-r1r2-final-focused.trx`,
SHA256 `c99462832b6b8ef4697957c9b0020388b40ace5a761a8959a0ef5ed032e99759`.
Прежний unfiltered2170 на source58ff295 — исторический gate; на текущий SHA его
результат не переносится. Полная suite и прежние GUI matrices не повторялись.

Собственный connected tool проверяет Membership cancel → DocumentWork normal
close → reopen → owner shutdown при открытом FolderName child. Writes не выполняет.
Scoped tests доказывают fault handling и порядок переносимой координации.
Отдельный narrow GUI нужен для фактического WPF framework owner/child Closed и
завершения всего процесса на изменённом пути; этих framework events переносимые
tests не создают. Прежний connected search на source58ff295 не повторялся.
Первый отказ hidden-toolbar selector исправлен маршрутом через неизменённый
Resolve-ScenarioCommand. Затем отдельные tool failures: disabled work command
после возврата фокуса, nonfocusable row peer, отсутствующая Document.1 после
закрытия. Последняя поправка явно возвращается в реальную рабочую папку,
ожидает строку и фокусирует grid; не подменяет состояние приложения.
Original failed receipts сохранены в TEMP и не переименованы в PASS. До последней
поправки Membership и normal DocumentWork close проходили, но owner/child exit
этими частичными результатами не доказан. Собственные application instances
каждого failed case завершены и отсутствие подтверждено; StandReleaseSuccess=false.

После последней поправки два preflight отказали до запуска приложения:
PowerShell PID17024, Windows session2, command line недоступна текущему session3.
Lease был свободен; это отказ классификации процесса, не доказанная активная GUI
занятость. По указанию пользователя ожидалось изменение допуска; чужой процесс/
ACL не менялся. Отказ допуска не является GUI case.

По новой команде пользователя «попробуй ещё раз» допуск прошёл.
Итоговый connected run **08:38:13–08:38:33 UTC, 3 named checks PASS**:
Membership actual close/release; DocumentWork normal actual close/release и
повторное открытие; owner shutdown с открытым FolderName child. Application
PID1912 normal exit0; actual instance gone, OwnExitProven=true,
StandReleaseSuccess=true. Четыре fresh inventories пусты после acquire, перед
case, после actual exit и перед final release. Decoder не наблюдался; synthetic
run не подтверждает native transport. DB writes не выполнялись.
Private artifacts:
`%TEMP%/docview-a06-r1r2-gui-retry-42be59d4f7c54fabb1a5fd7c483057bc`.
Скриншот `SearchOwnerCorrections/owned-folder-child.png`, **470×201**, SHA256
`23519a205be44cc29278dd6d95aa1c0f9fbe565b85620138a4225622dd1ce112`, просмотрен:
форма создания папки, поле имени и Create/Cancel перед owner shutdown. PNG не
коммитится, matched before/after parity не заявляется. Machine receipt хранит
binary/artifact hashes и source/test/tool provenance.

Точный whitelist30, LegacyParityVisuals/CommandIcons, shared supervisor/guard,
Persistence/DataAccess и project files неизменны. MainWindow.cs/Layout/Display/
DocumentMenu уже возвращены А в revision8; прежнее обозначение этих четырёх
файлов как B-reserved в host report было ошибочным. В этом correction batch
из них менялся только A-owned MainWindow.cs.
Untracked DocumentEditingHostService.cs сохранён без чтения/изменения/commit.
SQL/native/browser/production gates, исторический F06 и real catalog-worker
cold read не закрыты. Review acceptance принадлежит координатору.

При публикации получены и обычным merge сохранены coordinator docs-only updates
до `929b6e5`; product/test/tool source не изменился, успешные checks не повторялись.
После review текущего пакета — WAITING_FOR_MERGE. MERGE-VAL-02 выполняется только
по отдельному заданию на exact опубликованный integration SHA; новых веток или
большого этапа этот handoff не создаёт.
