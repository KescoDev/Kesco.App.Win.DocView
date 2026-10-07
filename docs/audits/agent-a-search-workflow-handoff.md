# A-DEV-06 — поиск, выбор и закрытие, 07.10.2026

**IMPLEMENTED / PORTABLE VERIFIED / CONNECTED SEARCH GUI VERIFIED / F06 OPEN / REVIEW PENDING.**
Текущие A06-R1/R2 source corrections, 47/47 affected regressions и успешный
connected owner/child GUI (3 PASS, normal exit0, stand released):
[дополнение](agent-a-search-workflow-corrections.md). Ниже сохранена provenance
исходного source58ff295; полный gate не переносится на correction SHA.
Связный поиск проверен на synthetic стенде. Полная runtime/production-приёмка не заявляется: соседняя диагностика сохраняет конкретный отказ F06.
Задание: [agent-a-search-workflow-8h.md](../tasks/agent-a-search-workflow-8h.md),
coordinator `4389162b645047d40e255d83ac42652645d1ad80`, ownership revision8.
Source/test/tool и итоговый tested SHA:
`58ff295fa9f03894bbc690ddfb5528dd29439559`.
[Машинный receipt](agent-a-search-workflow-receipt.json) содержит counters,
binary fingerprints и hashes исходных TEMP artifacts. SHA этого handoff —
commit публикации, устанавливается по истории именно этого пути, без self-hash.

## Изменения и источник поведения

Перед изменениями составлен [список реальных пробелов](../features/agent-a-search-workflow-assignment.md).
Exact B picker blob `44797f398f35f81387274460dea12591b4f3d262` получен вместе
с назначением; две принятые настройки ContextMenu font сохранены.
Legacy SelectDocUniversalDialog OK/Cancel/Retry возвращает исходный XML;
DIV-008/049/050/051, single anchor, query/access revalidation и preview-link
scope не менялись. SQL/Application read/write targets не менялись.

- BUI04-A-CLOSE-01 исправлен в source: SearchWindowShutdown запускает один
  cleanup, final Close всегда ставится в Dispatcher queue. Repeat/owner close
  присоединяется к той же операции; completion связан с actual Closed и drain,
  ошибка cleanup не выдаётся за успех до закрытия. Framework owner-close без
  отдельного Closing callback также запускает drain. Независимые owned ресурсы
  освобождаются даже после ошибки предыдущего cleanup.
- Picker получил видимую кнопку «Обновить» после initial-load error и для
  явного перечитывания результата. Старые card/preview очищаются до новой
  публикации. Успешный новый выбор снимает предыдущую selection error,
  сохраняя отдельную page integrity diagnosis.
- LookupWindow запрещает выбор старой страницы через double-click во время
  загрузки, показывает loading/empty feedback и ставит фокус в поиск.
  Detached draft и существующий публичный LookupViewModel contract сохранены.
- FoundSearchWindow, LookupWindow, SharedFolderMembershipWindow и его Core
  model используют наблюдаемый drain. Зависимый A-owned DocumentWorkWindow
  получил CloseOwnedAsync, чтобы родитель мог дождаться actual child closure;
  повторный Dispose из async-void Closed handler удалён. B FolderNameWindow
  не менялся: A adapter использует его существующий FinishAsync и Closed.
- QueryReview фокусирует безопасный ответ «Нет». Его invalidation/Closed
  subscription contract уже был корректен. SharedMembership права, detached
  input, подтверждение удаления и reconciliation проверялись существующим
  controller; новых DB writes или новой бизнес-семантики не добавлено.

Фактический основной entry сейчас MainWindow → SourceSearchWorkflow →
SourceSearchWindow/linked picker; SourceSearchWindow зарезервирован Б и не
менялся. FoundSearchWindow — сохранённый альтернативный View, в текущем main
entry не конструируется. Проверка его исходников не является доказательством
его runtime-доступности. Существующий SourceDocumentSelectionViewModel уже
возвращает «Изменить» к reviewed.Xml; его поведение не переписано.

## Проверки

- Focused dotnet format по изменённым C# и verify-no-changes: exit0.
- `dotnet build 'Архив документов.sln' -c Release --no-restore -v:q`:
  **0 warnings / 0 errors**. Schema/column verification не запускалась.
- Один итоговый unfiltered gate на source58ff295 через
  `tools/validation/search-workflow/Invoke-SearchWorkflowTests.ps1`:
  **2170 total / 1965 executed / 1965 PASS / 0 FAIL / 205 skipped**,
  native exit0, normal exit=true, 300.75s, supervisor deadline900s.
  SQL/save opt-in удалены из окружения дочернего процесса. Это не полный
  SQL-enabled stand gate. Skipped205 установлен по TRX UnitTestResult;
  счётчик TRX Counters.notExecuted=0 сам по себе не означает отсутствие skips.
  Own test PID3436 отсутствует после фактического выхода.
- Все **14/14 новых regressions PASS** в этом же финальном gate:
  sync/async cleanup, repeat/owner close, cleanup errors, actual Closed,
  independent resource drain, initial cancel/reopen/error/retry, exact Edit
  draft, late metadata и late painted frame. Последний использует renderer,
  намеренно игнорирующий cancellation: старые pixels очищаются сразу,
  публикуется frame только нового anchor. Page integrity warning не теряется.
- В процессе: первоначальный scoped набор53/53 и final affected recovery6/6
  PASS. Это промежуточные working-tree observations; итоговая provenance
  привязана к unfiltered58ff295. Первые ошибки компиляции при разработке тестов
  исправлены до финального gate; успешными runtime receipts не переименованы.
- PowerShell parser: оба новых инструмента PASS.30 B-reserved Views,
  LegacyParityVisuals/CommandIcons, project files, Persistence/DataAccess,
  shared supervisor/ACL и coordinator state/ownership не изменены.

## Connected GUI и сохранённые отказы допуска

Подготовлен один connected scenario в собственном
`tools/validation/search-workflow/Test-SearchWorkflow.ps1`: linked selection →
новое окно → refresh → Edit/exact retained summary → cancel/reopen → owner
shutdown. Wrapper использует принятый A guard, fresh inventory после каждого
acquire, finite shared supervisor и independent actual identity/exit proof.
После разблокировки стенда сценарий **выполнен успешно** на source58ff295 (checkout4b3341d; product/test/tool binaries неизменны).

Первые две попытки допуска (вторая после завершения scoped test process) остановились
на **StandPreflightSurvivors до worker/DocView**. CasesStarted=0,
Acquired=true, MutexReturned=true, StandReleaseSuccess=false. Actual own GUI
exits не применимы: приложения/decoder не запускались. Вторая инвентаризация
содержала8 устойчивых unreadable процессов; ОС GetOwner возвращает2
(access denied), command lines недоступны. Их назначение не устанавливалось
по предположению, чужие процессы не завершались, guard/ACL не ослаблялись.
Первый refusal receipt сохранён отдельно; повторением GUI матриц или
случайным retry-to-PASS он не заменён. Эти отказы не заменены успешным receipt.

Private artifacts, не включённые в Git:

- `%TEMP%/docview-a06-focused`: первые scoped и affected recovery TRX.
- `%TEMP%/docview-a06-final-tests-b3087e22717b42aa9bc862519c975c55`:
  итоговый TRX и original supervisor/pipe artifacts.
- `%TEMP%/docview-a06-gui-8bd9e5c55a54497db23b0cdcaf97bc16`:
  первый сохранённый preflight refusal.
- `%TEMP%/docview-a06-gui-final-0d2dfe0728ae44b0a9ae1a1c93936372`:
  повторный свежий refusal после scoped exit.

После сообщения пользователя о разблокировке третий fresh preflight по-прежнему
отказал: два unreadable PowerShell, GetOwner=2, CasesStarted=0. После устранения
этой блокировки четвёртая попытка прошла: fresh inventories пусты после acquire,
перед case, после actual exit и перед final release. Original receipts сохранены.

Connected run 06:53:28–06:54:22 UTC: linked selection, быстрая смена1001→1002,
отдельное Document.Window/возврат, Refresh/очистка выбора, повторный выбор1001,
Edit с точным retained summary, cancel/reopen и owner-close при открытом nested
picker. **3 named checks PASS**, application PID18388 actual exit0, собственная
identity отсутствует, OwnExitProven=true, StandReleaseSuccess=true. Отдельных
native decoder instances не наблюдалось: synthetic preview не доказывает native
worker/transport. После runtime source не менялся; успешный portable gate не
повторялся после tool/docs-only правок.

`SearchWorkflow/picker.png` — синхронизированный after checkpoint, **616×588**,
SHA256 `d8d698076b8bf7ede6af0e115401fa97613332e81dd081ffa7b268e56c628e99`.
Проверен визуально: список документов, лица, связи, preview/страницы и Refresh/OK/
Cancel присутствуют. Это текущая synthetic композиция, не before/after parity и
не legacy/high-DPI приёмка. PNG остаётся в TEMP, в Git не включён.

## Ограниченная соседняя диагностика и remaining findings

Один narrow diagnostic workflow в новом A-only
`tools/validation/search-workflow/Test-SearchNeighborReadiness.ps1`: initial
shared read → membership open/cancel → owner SharedAccess → Lookup cancel →
повторное открытие. Без grant/membership writes, SQL, browser и общей матрицы.
Начальная попытка не смогла открыть lease (UnauthorizedAccessException); после
минутного ожидания доступ восстановился без ACL changes. Первый фактический
прогон на tool4511eb7 остановился из-за ошибки собственного скрипта: helper
не нашёл popup command. Существующий shared scenario использует прямой UIA
InvokePattern на найденном popup, поэтому исправлен только private script.
Одновременно аварийный cleanup переведён на доступный в Windows PowerShell5
`Process.Kill()` для отдельно сохранённых owned instances; `Kill(bool)` там
не поддерживается. Первый failure и его неполный cleanup receipt сохранены;
следующий fresh preflight не принимал отсутствие own exit proof за успех.

Диагностика на tool `64e34b3f2abfc97ce34048cb6e422d7a15c2f46a`:
**2 named checks PASS** — Membership initial read/cancel/actual close и первое
SharedAccess/Lookup initial read/cancel/actual close. Затем **FAIL при повторном
SharedAccess**. Captured state 07:01:40 UTC: owner Folder.1.11 IsSelected=false,
Refresh enabled=true, SharedAccess enabled=false, Membership/Lookup отсутствуют.
Это конкретный отказ readiness, соответствующий открытой теме F06, не доказанная
причина прежних отказов. Причина потери owner selection не установлена; predicates
и reservations Б не изменены. UI root/menu wiring живёт в B-reserved MainWindow.cs/
Layout.cs; точечный transfer понадобится только при доказательстве необходимой
правки этих файлов. Результат адресован координатору этим handoff.

Failure cleanup: PID12568 actual exit=-1 после завершения только собственного
процесса; identity отсутствует, OwnExitProven=true. StandReleaseSuccess=false
сохранён из-за failed case, физический mutex возвращён. Это **не normal exit0**
и не GUI PASS соседнего workflow. Исторический F06 остаётся
**OPEN / DISABLED ON REOPEN / OWNER FOLDER NOT SELECTED / ROOT CAUSE UNESTABLISHED**.
После этого отказа пользователь отдельно поручил исследовать хост; instrumented failure и controlled probe описаны ниже.

catalog-worker-startup-read-flakiness остаётся **OPEN / REAL CATALOG WORKER READ
NOT EXERCISED BY SYNTHETIC RUN**. Synthetic main/search/lookup initial reads
прошли, но этого недостаточно для NOT REPRODUCED или закрытия native IPC finding.
Production/SQL2008R2/native/B14/browser/high-DPI/legacy-runtime gates сохраняются.

Дополнительные private evidence paths (не в Git):

- `%TEMP%/docview-a06-gui-resume-a20e49adaa844994abf5919fa675f6cf`: третий refusal.
- `%TEMP%/docview-a06-gui-ready-92cc2520246d48ab8fc48f7951002e81`: успешный connected GUI,
  after PNG, original result/lease/exit proof и четыре fresh inventories.
- `%TEMP%/docview-a06-neighbor-a041e57c79fa4473a034c0183b5ae624`: lease access denial;
  worker не запускался, case/exit receipts неприменимы.
- `%TEMP%/docview-a06-neighbor-ready-a581a607a78a46239c3da4f99655b0f6`: первая tool failure,
  original supervisor/worker failure, неполный own cleanup proof сохранён.
- `%TEMP%/docview-a06-neighbor-fixed-565bd378a1d745d587ef5c07aa08ed36`: captured reopen
  failure, successful preceding checks, actual owned exit=-1/identity absent.

## Кандидаты READY_FOR_VISUAL

Следующие A-owned файлы готовы к source review для будущего visual batch;
это список кандидатов, не самостоятельная передача Б и не runtime acceptance.
Connected search GUI прошёл. Lookup/Membership initial read/cancel проверены; соседний F06 reopen failure остаётся отдельным gate и не выдаётся за PASS:

- `src/DocView.Presentation.Wpf/Search/SearchDocumentPickerWindow.cs`
- `src/DocView.Presentation.Wpf/Search/SearchQueryReviewWindow.cs`
- `src/DocView.Presentation.Wpf/Catalog/LookupWindow.cs`
- `src/DocView.Presentation.Wpf/Folders/SharedFolderMembershipWindow.cs`

FoundSearchWindow/CriteriaEditor не заявлены готовым текущим main entry только
на основании исправлений lifecycle альтернативного View.30 текущих Views Б
не затрагивались. Дальнейший функциональный этап этим handoff не открывается.
Публикация — ordinary push исключительно `codex/agent-a-development`, затем
remote HEAD verification и review координатора. Незакоммиченный
`DocumentEditingHostService.cs` сохранён без чтения, изменения и включения в commit.

## Host/focus control requested by the user

После просьбы пользователя исследовать хост выполнена отдельная causal diagnosis,
не случайный retry-to-PASS. [Host report](agent-a-search-host-diagnostic.md)
разделяет Windows session/process access, lease security и выбор/фокус WPF.
Instrumented toolcc137a2 воспроизвёл тот же отказ: до повторного выбора foreground
на Windows Terminal, Folder.1.11 ещё выбран; после Select/возврата foreground
на DocView выбор сменился на прежнюю SharedFolder.3.302. Menu focus уже не меняет
этот результат. Original observations/after-failure PNG сохранены и просмотрены.

Один controlled probe на tool `1937b3bbfadb7848673f49dfd3b14d5a3622de0e`
явно фокусирует только owned TreeViewItem Folder.1.11 перед Select. **3 named
checks PASS**: Membership read/cancel/actual close, SharedAccess/Lookup read/cancel,
reopen/owner-close при открытом Lookup. PID18900 actual normal exit0, identity
gone, OwnExitProven=true, StandReleaseSuccess=true. Captured observations показывают
Folder.1.11 selected=true до и после повторной активации. Product source/binaries,
правила прав и shared tools не менялись. Private-script focus correction разрешает
этот captured synthetic route, но не закрывает все исторические F06.

Между отказом и control стенд ожидался по указанию пользователя; ACL denial и
preflight cases0 не считались runtime попытками. После освобождения lease новый
wrapper заново выполнил обязательный fresh preflight. Runtime artifacts:

- `%TEMP%/docview-a06-host-focus-ready-17a3052d351c488295bcde4ee6a88810`:
  instrumented failure, host-selection-observations и private failure PNG.
- `%TEMP%/docview-a06-host-focus-control-free-a70747eb0a2e4933a307effaf7fa2a5a`:
  successful controlled probe, original result/lease/exit proof, fresh inventories.

Host facts: current non-elevated RDP Windows session3 и unreadable peer Codex/
PowerShell session2 объясняют различие доступа при одинаковом Codex. Mutex owner
не установлен (ReadPermissions тоже отказан), ACL не менялся. Перезапуск Windows
в03:35 МСК и установленные07.10 updates установлены локально; их причинная связь
с отказами не доказана. Рекомендация для общего stand — одинаковые Windows identity,
elevation и interactive session плюс действующий exclusive lease, не обход guard.

Final status: connected search и controlled neighboring synthetic GUI verified,
исторический F06 **OPEN / CURRENT SYNTHETIC FOCUS-DEPENDENT REPRODUCTION / PRIVATE
TOOL CORRECTION / NO PRODUCT FIX**. Real catalog-worker read/production gates open.
