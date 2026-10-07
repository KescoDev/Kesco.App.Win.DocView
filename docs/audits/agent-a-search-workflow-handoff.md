# A-DEV-06 — поиск, выбор и закрытие, 07.10.2026

**IMPLEMENTED / PORTABLE VERIFIED / GUI BLOCKED / REVIEW PENDING.**
Полная runtime-приёмка этапа не заявляется.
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

## GUI и blocker

Подготовлен один connected scenario в собственном
`tools/validation/search-workflow/Test-SearchWorkflow.ps1`: linked selection →
новое окно → refresh → Edit/exact retained summary → cancel/reopen → owner
shutdown. Wrapper использует принятый A guard, fresh inventory после каждого
acquire, finite shared supervisor и independent actual identity/exit proof.
Это подготовленный сценарий, **не выполненный GUI PASS**.

Две попытки допуска (вторая после завершения scoped test process) остановились
на **StandPreflightSurvivors до worker/DocView**. CasesStarted=0,
Acquired=true, MutexReturned=true, StandReleaseSuccess=false. Actual own GUI
exits не применимы: приложения/decoder не запускались. Вторая инвентаризация
содержала8 устойчивых unreadable процессов; ОС GetOwner возвращает2
(access denied), command lines недоступны. Их назначение не устанавливалось
по предположению, чужие процессы не завершались, guard/ACL не ослаблялись.
Первый refusal receipt сохранён отдельно; повторением GUI матриц или
случайным retry-to-PASS он не заменён. Новый synchronized PNG отсутствует.

Private artifacts, не включённые в Git:

- `%TEMP%/docview-a06-focused`: первые scoped и affected recovery TRX.
- `%TEMP%/docview-a06-final-tests-b3087e22717b42aa9bc862519c975c55`:
  итоговый TRX и original supervisor/pipe artifacts.
- `%TEMP%/docview-a06-gui-8bd9e5c55a54497db23b0cdcaf97bc16`:
  первый сохранённый preflight refusal.
- `%TEMP%/docview-a06-gui-final-0d2dfe0728ae44b0a9ae1a1c93936372`:
  повторный свежий refusal после scoped exit.

F06 и catalog-worker-startup-read-flakiness остаются **OPEN / CURRENT RUNTIME
DIAGNOSIS BLOCKED**. Существующие shared readiness predicates исследованы по
source; причина исторических отказов не установлена. Попытка допуска не даёт
оснований исправлять их спекулятивно или объявлять NOT REPRODUCED/PASS.
Production/SQL2008R2/native/B14/browser/high-DPI/legacy-runtime gates сохраняются.

## Кандидаты READY_FOR_VISUAL

Следующие A-owned файлы готовы к source review для будущего visual batch;
это список кандидатов, не самостоятельная передача Б и не runtime acceptance.
Connected GUI должен пройти после восстановления достоверного stand inventory:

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
