# Статус 10.10.2026: handoffs объединены, прежнее ACTIVE назначение окончено

Оба результата включены в bd56399b5ae19471bdf5305dbc56835c324471af. Сейчас А выполняет [MERGE-ONLY-07](agent-a-merge-only-validation-2026-10-10.md) в codex/docview-rewrite, Б WAIT_MERGE_ONLY_07. Следующий функциональный этап только после PASS/review; нижеследующий пакет/план исторический и повторно не запускается.

---

# B-NATIVE-FORMS-07 — native сохранение, мутации и электронные формы

**ACTIVE — ПОЛНЫЙ НЕЗАВИСИМЫЙ ПАКЕТ. Работа только в указанной новой ветке; integration ведёт координатор.**

Рабочая ветка: **codex/agent-b-native-save-forms-2026-10-09**. Принятый product: **d67a844b023218a6bd9d3d7fd74603d61facc746**, tree **03bedd15f022cb20de4cea73b64061bd11fa49fb**. Исходный merge **5109c92cdec23a9255cfcdff52d11a9982e2ff27**, tree **aa89a12832c90609378ca56a74c052a448d6790c** принят как PASS_MERGE_ONLY, remaining_merge_defects=0. Общая база создания обеих веток/current integration до активации: **c9216346cbc3eadf10dcf9668b7d5bcf858753ff**, tree **7d536f6a89fd9115121acabd70deded137ace9d9** (добавлены отчёт и isolated proof, product после d67a844 не менялся). Activation commit: **df9597cc5af7a28b1878c64351427f3f192e911b**, tree **ce913878d87ed8ece7b5021e4207f30bcd29f810**. Обе новые ветки созданы, задания проверены readback; последующий completion marker меняет только документы. Обязательны [ownership/план](post-merge-parallel-plan-2026-10-09.md), [review](../audits/merge-2026-10-09-evening/coordinator-review.md) и stopped closure Б. Scope: **BGA-005/006/007/008/014/016, M09E-04**, соответствующая часть B13–B18 native gaps и полная доступная проверка своих finished paths. Запуск/SQL logging/settings/IPC/R09 у А.

## Б0 — source matrix и независимый adapter seam

Сохранить accepted fixes R04a/R02/R03/R05/R06/R07 и их scoped evidence. Не повторять всё их тестирование. Создать docs/features/native-save-forms-completion/{source-matrix,acceptance-matrix,integration-handoff}.md. По каждому active legacy пути: исходный method/DALC/SQL call, identities, admission, server-owned effects, known/unknown outcome и recovery. No new fields/procedures/retry/workflow.

Использовать существующие DataAccess APIs, artifact/journal/recovery owners; их общие реализации у А не менять и не дублировать. Собственный пакет обязан собираться от activation baseline; новые интеграционные helper/ports additive. Program/MainWindow.cs/Startup/ArchiveShell/ArchiveWorkspace и DocumentWindow.cs не редактировать. Own MainWindow.ElectronicForms.cs, MainWindow.Features.cs, FeatureEntryPoints.cs, DocumentWindow.Actions.cs, native DocumentSave/ArchiveMutations/ElectronicForms roots и связанные Persistence/business tests. NativeFaxDesktop/NativeIncomingDesktop preference wiring у А; не изменять их конкурентно.

## Б1 — завершить остановленный post-save handoff (M09E-04/BGA-016)

WIP f17d0f21 сохранён в baseline и имел только build proof. OpenSavedFormNativeAsync не должен считать один IsVisible доказательством initialization. Оформить typed result: captured window ownership, actual initialization/route acceptance, отказ/неопределённость и отдельно server persisted form. Наблюдать поздние ошибки и корректно освобождать регистрацию/owned browser.

Существующий дочерний DocumentWindow после reuse имеет старый initial: перед SelectElectronicFormAsync получить fresh authority/details/catalog в captured scope через доступный controller.RefreshAsync/existing ports. Не заимствовать текущий main preview, не менять чужую selection, не обходить dirty guard. Main/child close, cancellation/construction/revoke и missing/deferred URL не оставляют orphan window или false success.

Committed Save receipt/DocumentId неизменны; optional form failure не повторяет Save и не выдаётся за rollback. Проверки new/reused viewer, catalog change/form deleted, authority revoked, failure before/after ownership, cancellation/parent close, repeated optional request. Actual owned WPF/browser lifecycle на controlled ports, без новых production endpoints.

## Б2 — native replace/copy/previous rendition (BGA-005)

По исходному workflow реализовать отсутствующий production adapter/full facts и entry admission. Capture исходного selected image/document, actor, source/target authority, actual artifact/revision, destination/replacement relation. Original legacy commit matrix и server calls сохраняются: client не пишет дополнительные audit/version/default fields.

Cases: same/different document, printed previous rendition, released/signed/stamped restrictions, conflicting current version, source changed/missing, rights revoked до commit, cancellation до записи и в commit window, known failure/Unknown. Capability остаётся gated пока нет полноценного пути. Проверить точные native optional actions/recovery without replay. SQL actual writes только разрешённые own fixtures; отсутствие внешней среды не заменяет unfinished adapter.

## Б3 — merge и delete (BGA-006)

Довести image/document/electronic-form delete и merge через original admission/full facts и commit boundaries. Отличать реальные persisted identities, связанные документы/формы, rights/history/dependency restrictions и server-owned cascades. Не добавлять новые SQL workflows, предварительное фальшивое UPDATE или client-maintained fields.

Owned source/target locks/pins и dirty guards должны сохранять текущие редакторы и чужие окна. Confirmed commit, partial/uncertain side effects, failure и reconcile дают явные outcomes; repeat action не повторяет уже committed write. Проверить как each operation прекращается до запрещённого side effect при stale facts/revoke. UI commands показывают честную доступность и объяснение; общий shell wiring через typed handoff А.

## Б4 — выбранные страницы/remainder и missing-group (BGA-007/008)

Сохранить фактический порядок/подмножество/crop/rotation/annotations из единого finished artifact. Реализовать native replacement остатка и обязательную missing-group continuation по legacy exact identities/sequence. Не копировать весь файл в память, не подменять native flow существующим synthetic stand path. Без повторного decode/пересохранения там, где пригоден already-owned artifact.

Проверить empty/all/subset, last page, odd ordering, multi-frame PDF/TIFF, protected content, close/cancel между этапами, fail/Unknown после commit, restart/recovery. Убрать только gates для реально законченных и проверенных capabilities. Не создавать second journal/store/lease protocol.

## Б5 — электронная форма без изображения и печать (BGA-014)

Исходные fn_ПечатныеФормы(@DocID), HTML/Report2005 branching и active UI route изучить до реализации. Подготовить portable print producer/typed renderer handoff без выдуманного SelectedImage, endpoint/version/language. Permission/identity/version/result artifact/audit должны относиться к реально захваченной электронной форме.

Сохранить исходную независимость Print от Email и original audit timing. IPC PrintDoc в pinned legacy является no-op — не активировать его. Legacy IE POC не объявлять production renderer. Если реальный renderer server contract недоступен, завершить source-backed contract/negative handling/controlled actual worker adapter и точный external gate; не оставлять generic NotImplemented в доступной independent части.

Cover image absent/eform present, no eform, revoked/unsupported type, wrong renderer response, timeout/cancel/owner exit, stale version, no print/audit on refusal. Реальный printer/UDC/devices USER_DEFERRED; эти fake ports не называются physical printing.

## Б6 — native save/forms UI своей области

Формы сохранения, replacement/merge/delete confirmations, optional-form chooser и electronic-form workflow довести до legacy composition в пределах смысловых/доступных отличий. Показ actual field/error/progress/outcome, Cancel/close/keyboard/tab order/UIA, отсутствие busy double-submit и enabled no-op. Source-localization strings не переводить через новый параллельный global language engine; использовать existing contract, потребность в новых resources передать А.

А не меняет эти views; Б не правит Main/settings/common DocumentContentSurface. Для отсутствующего shared menu/constructor binding дать точный additive handoff (method/signature/required owner/cancel/drain/CanExecute), не конкурентный edit чужого файла. Свои existing routed entry points использовать непосредственно, когда они уже доступны в baseline.

## Б7 — recovery и адресные регрессии полного пакета

Fault matrix вокруг каждого original commit boundary: denied prewrite, file prepared, SQL uncertain, committed before acknowledgement, optional followup failed, cleanup debt, restart. Existing Unknown запрещает automatic replay; explicit reconcile опирается на сохранённые факты/identity/digest, не угадывает успех. Cancellation не означает rollback после known commit. Проверить files/streams/native workers/owned windows освобождены либо debt наблюдаема.

Адресно проверить affected consumers acquisition/fax/UDC/editor/new/rendition/save-as и existing message/output seams только если твои signatures/ownership изменились. Старые accepted UNC/PDF/font/layer матрицы не прогонять полностью без изменения соответствующих roots. Сборки/tests/actual WPF+owned workers связать с final source; schema checks не включать.

## Б8 — evidence и integration handoff

Для каждого BGA дать FIXED_SCOPED либо конкретно оставшийся independent/external gate. Не превращать reported live-domain limitation в оправдание незаконченного production code. Предоставить old→new capability mapping и точные expected constructor/menu deltas А, без moving branch merge.

Audit root docs/audits/agent-b-native-save-forms-2026-10-09/; tools/validation/native-save-forms-completion/; proposals docs/proposals/agent-b-native/. Новые DIV202–249, после проверки отсутствия ID; additions пока в own proposals. Common progress/CSV/coordination/AGENTS не менять. А может ещё работать над logging/startup — это не препятствие завершению самостоятельного native пакета на baseline.

## Общие правила и завершение

Полный пакет выполняется последовательно до исчерпания доступной независимой работы, без остановок после мелких checkpoints. Не создавать занятость full suite/повторными уже зелёными матрицами, искусственными stress loops или бесконечным ожиданием другой ветки. Фиксировать законченные блоки обычными commits/push только в свою назначенную ветку.

Перед работой проверить свежие AGENTS/state и указанный coordinator accepted base. Preserve local/untracked/experiments, protected DocumentEditingHostService.cs read-only; никаких reset/clean/force, legacy/submodule edits. .NET10/WPF C# без XAML, MVVM/portable Core, original SQL2008R2 server-visible access patterns. Schema/column checks OFF, full-page cache OFF. Default logging/SQL rules и запрет secrets сохраняются. Нет общих блокировок даже одного RDP-сеанса; finite supervisor, unique invocation mutex, собственные PID/starttime/session/descendants/fixtures и доказанный cleanup.

Реальные домен/SQL2008R2/production web/EWS/принтер/UDC/fax/scanner остаются отдельными разрешёнными gates; publication новых RC USER_DEFERRED. Не инсталлировать drivers/master/DDL/grants, не подменять неизвестные внешние контракты. Старые packages не объявлять текущими. При недоступном внешнем шаге закончить независимый код/controlled proof и продолжить пакет.

Финальный report.md/json в собственном audit root: findings→commits/files→checks, source/tree/binary hashes, первый failure и disposition, actual vs synthetic vs untested, owned cleanup, оставшиеся gates. Public handoff, progress proposal и новые DIV записывать в свою директорию proposals, общий реестр/AGENTS/state/ownership не менять. Coordinator затем сведёт оба отчёта и выполнит integration review. Без явного назначения не импортировать moving ref другого агента и не менять integration/main.
