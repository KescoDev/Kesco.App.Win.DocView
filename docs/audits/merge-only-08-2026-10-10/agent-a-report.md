# MERGE-ONLY-08 — отчёт А

**PASS_MERGE_ONLY**, `remaining_merge_defects = 0`. Объединённая версия прошла
доступную affected проверку. Product corrections не потребовались; production/B20
приёмка и C08-I1 main wiring этим результатом не закрываются.

## Exact source и двоичные файлы

Product **b35ed189fd7991d36eb6283d4ec27cf24937a6b3**, tree
**69eea89de73665b3d4cbab7b4b806f5146832060**. Exact merged reports:
А `6dce2218e3ffb3bafc84a93977d5291aadd19d9e`,
Б `b4df95ca883a3beb29ac62d4fa9b9401445566ef`.

Начальный checkout `6505902f8a7124a29799269b671d3a89629f96a2`, tree
`4a6256b58a1c7cc4b47414c97a62b1e02dd9e902`: поверх product только coordinator docs.
Проверенные runtime harnesses зафиксированы в
**0a3210c08d22e1ce8d04d0ccb4454762a85426ce**, tree
`d570018d41a6a6a3554dd9f16c0b804bb4644118`. Сборка WPF и тесты выполнялись до
этого validation commit, на тех же product/test исходниках; после сборки изменялся
только проверочный код. `git diff --exit-code b35ed189 HEAD -- src tests` пуст:
product по-прежнему b35ed189, validation/report commit не новый tested product.

| Общая сборка | SHA256 |
| --- | --- |
| WPF DLL | `11926FB2C15253E9E39FDE05AF14D807ECA27995D9F943C141EA1CFCE1D55EA2` |
| Core DLL | `8FDFEEAFBA4443B42081E61C10021A007819BBC21786AC9BB75DFA26671AD450` |

Все три runtime proofs записали хеши **фактически загруженных** WPF/Core assemblies,
совпадающие с этой общей сборкой. Wrapper перед запуском также проверил executable
и копии WPF/Core в output. Core в test output совпал. Хеши apphosts, proof DLL,
test DLL и заново собранного обычным build Debug ImagingWorker перечислены в
[agent-a-report.json](agent-a-report.json). Publish/переустановка worker не выполнялись.

## Проверки и результат

| Проверка | Результат |
| --- | --- |
| Affected Release WPF build | 0 warnings / 0 errors |
| Три proof projects и Debug ImagingWorker | Каждый 0 warnings / 0 errors; references используют общую сборку |
| Caption/language tests | 34 passed:20 RU/EN/ET literal caption rows +14 language regressions |
| Copy capture targeted tests | 5 passed:2 immutable view/selection cases,1 stable-ID/revision case,2 исходных new-rendition SQL matrix cases |
| Native Aborted recovery tests | 4 passed:1 mutation refusal,1 deletion refusal,2 actual recovery view cases Conflict/Denied |
| Unit tests суммарно | **43 разных passed, 0 failed, 0 skipped**, один targeted run |
| Actual copy proof | **7 разных scenarios**, все Correct=true |
| Actual A desktop proof | **74 assertion entries / 68 разных имён**, один bounded полный прогон этого существующего proof |
| Actual B fax proof | **36 разных assertion names**, включая literal EN/ET |
| Focused format / verify / diff check | Passed; только новый Program.Literals.cs, без постороннего форматирования |

В test compilation сохранились2 CA1416 и3 xUnit2031 из прежнего исходника. Source-changing
WPF build уже0warnings; прежний CS4014 notification route после объединения отсутствует.
Полный80/103/full suite и прежний reserve не повторялись; GUI assertions не суммируются
с unit tests как разные тесты. Exact test names и runtime check names есть в JSON.

Copy actual ShowCopyAsync/ShowOwnedAsync проверил StaleDuringAccess, StaleDuringActor,
SelectionDuringAccess: Conflict и0 capture/preparation/write. CancelRead также0effects.
UnchangedAll/UnchangedSubset сохранили исходный captured target/revision/pages и дают
по1 **controlled** write. ChangeAfterCapture: sole consumer Conflict/0write.
Caller А совместим с неизменённым ShowCopyAsync и optional constructor seam Б.
UI freeze/revision защита, dirty draft и owned close сохранены.

Desktop proof проверил actual menu admission/delete/merge/copy/exact GUID recovery,
imageless electronic form chooser→controlled SOAP→actual report worker→TIFF preview,
HTML unavailable без запуска и настройки подписи через confirmed preference source.
Контролируемые counters:4 mutations,1 copy intent,1 image-delete intent,1 form render;
catalog release2/print adapter release1, physical submissions0. Проверены также
parent close/construction cancellation и deferred notification cleanup.

Fax proof использовал **existing own factory route** и actual owned fax/recipient HWND.
EN/ET title, кнопки, accessible input name, заголовки колонок и initial/search status
проверены по буквальным ожидаемым строкам. Назад сохраняет EN Back / ET Tagasi.
Cancel не отправляет; controlled send→Unknown даёт1effect, повторная отправка
не redial, источник освобождён. Cancellation-ignoring read закрывается после drain,
поздний результат не публикуется.5 SQL reader calls — recording provider,0real DB writes.
Это не доказательство Program main wiring, которое остаётся отдельным C08-I1.

## Команды и проверочный код

Существующий `tools/validation/b19-b20/Invoke-ScopedCommand.ps1`: Case Build и
Case Tests, private TEMP, deadline300s. Filter полностью записан в JSON.
Новый `tools/validation/merge-only-08/Invoke-Merge08Proof.ps1`: Case Format,
BuildProofs, затем **последовательно** Copy, Desktop, Fax с ExpectedProof/Wpf/CoreSha256.
BuildProofs использует Release / m:1 / disable-build-servers / UseSharedCompilation=false /
BuildProjectReferences=false / DocViewSkipPublishedWorkers=true для proofs; затем обычный
Debug win-x64 ImagingWorker build. Общий WPF и test dependencies собраны заранее.
Новый runtime/resource/business код не добавлялся.

Validation changes: Core hash рядом с WPF hash в трёх существующих receipts;
literal fax assertions в отдельном partial helper; конечная job wrapper с уникальным
Local mutex и binary pins. В shared production Program, SQL, protected host, source/test
logic не внесено изменений.

## Первые отказы и cleanup

Первый **HARNESS** отказ: project-workspace dotnet format после успешного restore
превысил180s. Supervisor завершил только свою job (22 observed own processes),
whole tree/retained identities/pipes доказаны, mutex освобождён.
Corrective harness change: `dotnet format whitespace <folder> --folder --include Program.Literals.cs`
и verify без WPF design-time workspace; повтор прошёл нормально (5ownprocesses).
Product source не менялся и product proofs не повторялись из-за этого отказа.

При первом read-only экспорте metadata допущена лишняя закрывающая скобка PowerShell;
ParserError исправлен до экспорта. Сборки/runtime/source он не затронул.
Causal merge failures и unresolved harness failures: **0**.

Всего8 owned invocations:7 успешных финальных и1 первый formatter timeout.
Все подтвердили whole-tree exit, retained identities и pipes drain; **все8 mutex returned**.
Финальные Copy/Desktop/Fax завершились нормально, forced cleanup0, own windows0.
Shared admission/stand locks0, чужие процессы/файлы не очищались.
Private TEMP receipts/TRX/output сохранены; имена и SHA256 в JSON. Raw output,
снимки, fixture journals и документный контент в Git не включались.

## Оставшиеся gates и остановка

- **C08-I1 OPEN_PLANNED_FUNCTIONAL_INTEGRATION**: main Program recipients/language
  не подключались; отдельное назначение после scoped coordinator review. Existing
  [wiring plan](../../handoffs/agent-a-desktop-integration/fax-recipient-wiring-plan.md)
  сохраняется. Optional DS_user resolver требует доказанного local/RDP client name,
  без подмены SQL wsid или RDP server hostname.
- Native sendPorts/dialing выключены; source/authority/master.sp_SendFax job correlation,
  status/cancel требуют отдельного согласованного контракта.
- ADR0007 ordinary/printed previous/remainder — DECISION_REQUIRED; HTML renderer —
  отдельное решение. Эти gaps не merge regressions.
- Реальные report/device/fax/EWS endpoints, обычный доменный оператор, SQL2008R2,
  новая публикация остаются USER_DEFERRED/отдельными gates. Полная production/B20
  и post-B20 UI/performance приёмка не заявлены.

Реальных SQL соединений/архивных mutations/отправок/physical print/UDC/device effects,
DS_buh connections и нового package не было. Cache default OFF/schema checks OFF,
original SQL patterns, independent registry-first DS, общие diagnostics/log policies,
protected/local/untracked/experiments, legacy/submodules/main/tags сохранены.
Отчёт направляется обычным push в integration по временному MERGE-ONLY-08 разрешению.
После handoff работа остановлена для coordinator review; временное право product edits
в integration заканчивается.
