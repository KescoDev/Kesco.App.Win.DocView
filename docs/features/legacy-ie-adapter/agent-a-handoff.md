# A-IE-01 — Agent A handoff

07.10.2026, `codex/agent-a-legacy-ie`. Доставлен controlled POC, явный engine
opt-in, owned native host/IPC и исправление сеансового guard. **Реальная Legacy
навигация BLOCKED**: отрицательная проверка доказала отсутствие ресурсной
allowlist у managed Navigating. Это не production-ready adapter и не подтверждённая
совместимость реальных форм. [ADR 0011](../../adr/0011-temporary-legacy-ie-adapter.md)
объясняет решение и удаление адаптера после миграции форм.

## Результат и границы

Default Chromium и selectors сохранены. `DOCVIEW_WEB_FORM_ENGINES` читается один
раз в startup composition; пример синтетической записи: `https://forms.example=Legacy`.
Нужна также эта точная запись в AllowedOrigins; mapping не расширяет разрешения.
Неизвестный engine/неправильный origin/duplicate/oversize дают ошибку. Путь host
определяется из trusted installation, missing Legacy не вызывает fallback.
ElectronicFormDisplay сохраняет совместимость конструктора и disposal contract
для B-owned surfaces. Domain/Application/Presentation.Core не менялись.

Новый LegacyHost принимает только `--stdio`, протокол v1 и private pipes. Новых
script/eval/DOM commands нет. Unsupported selection bootstrap/reply явно Blocked.
Parent HWND/PID проверяются до создания и повторно при embedding; TopLevel=false,
WS_CHILD/no WS_POPUP, exact native parent и DPI context проверены. Ready требует
completion только фиксированного внутреннего about:blank; остальные Navigate
дают `LegacyResourcePolicyUnverified`/`OriginDenied`, Loaded не имитируется.
COM/events/Dispose принадлежат одному STA; writer queue32/timeout5 и прежние
parent job/deadlines сохранены. Не добавлялись modal exception dialogs.

Build/ordinary publish создают физическую sibling папку LegacyBrowserHost, как
BrowserHost. ReferenceOutputAssembly=false не вносит WinForms/COM API в основной
assembly. Собственные Legacy apphost/deps/runtimeconfig исключены из publish root.
Проверена публикация в TEMP; private-runtime/single-file stand packaging и
production deployment в этом задании не проводились.

Последнее прямое поручение пользователя отдельно разрешило изменение B-owned
guard/wrappers: foreign SessionId исключается **до** classification/CommandLine;
unreadable current-session runner остаётся fail-closed. CompletedDialogs,
CompletedDialogs-Adaptation, NativeTextReachability и новые IE wrappers используют
Local\DocView.AgentAB.StandLease. NativeText дополнительно читает строгий snapshot
перед GUI-only classifier. Global leases для shared SQL/archive сохранены.
B lifecycle/windows/ThumbnailLane/ViewModels/output roots не менялись.

После root fast-forward проверен source pin в LF/CRLF checkout: сырые SHA256
различаются, канонический Git blob `d2f8c0912d4bde3e2dd7586e306fb7b89a6f76ea`
совпадает. Обёртка проверяет этот blob принятого guard `e5e900b`, записывает
фактический raw hash и отвергает изменённый source. Три варианта прошли read-only
проверку, изменённый fixture отвергнут; GUI/SQL для этого не запускались.

## Проверки и точные статусы

| Проверка | Результат | Tested source / evidence |
| --- | --- | --- |
| Session guard | PASS19/19; четыре собственных hidden child завершились, survivors0 | `8593d366731a78ca7083416b811e2bfce747c710` + два проверенных guard-wrapper/test edits, committed `4851b973671eb63d9af17ffb5749badc8851868e`; raw hashes в receipt |
| Cross-session A/B fixtures | PASS20/20; foreign empty CommandLine исключена, current empty CommandLine вызывает RUNNER_COMMAND_LINE_UNREADABLE | IsolatedCimNoStandAccess; shared-resource A semantics сохранены |
| Browser/configuration/electronic contracts/architecture | PASS84/84, skipped0 | `c55546b0fc51b3ec4730e5d1caa7d148764fa87f`; проверенные portable files неизменны в delivery source |
| Desktop/LegacyHost/three validation projects | Build PASS, warnings0/errors0 | Финальные изменения проверены focused format+verify и build; no schema/column checks |
| WebOC runtime x64 | PASS: три main completions, fixed JS171, modes7/8/11, normal exit0 | `2782cd5bb3c6885c5a54aeb75f1bd31734df730f`, tree `0001f5aad9c13590d0215c65135d7f274fa44ebf` |
| Managed MSHTML resource policy | **FAIL**: четыре реальные чужие GET, по одному script/CSS/image/XHR; iframe/popup denied; negative aggregate completion timeout10s | Отдельный результат runtime proof; runtime PASS не открывает policy gate |
| Native LegacyHost + Chromium regression | PASS8 сценариев, 8 actual exits, forced cleanup0; MSHTML loaded в owned LegacyHost, отсутствует в WPF proof owner | `8593d366731a78ca7083416b811e2bfce747c710`, tree `eb4737a64d060e75554246686b606eb43fe61cb5` |
| Chromium resource regression | Две actual main loads, denied-origin HTTP GET0, normal exit0; **TCP preconnect1 без GET наблюдался** | Existing Chromium implementation не менялась; это не обещание полной network isolation |
| Ordinary TEMP publish layout | PASS: оба sibling hosts, root Legacy assets0 | Source files committed `cd72329`; опубликованный бинарник отдельно хеширован и не объявляется native-tested binary |
| Real form / IWA | **BLOCKED** | Нет утверждённого staging endpoint; Kerberos/NTLM/SPN/zone/prompt/submit/callbacks не выдумывались |

На стенде Windows11 Pro 10.0.26200 x64 / .NET10.0.12, actual96 DPI. Проверены
actual native styles/parent/DPI/physical480×260 resize, parent minimize/restore,
focus acknowledgement, Close и stdin EOF, чужой parent PID, selector denial,
oversize/unknown-field/partial-header rejection и command correlation.
Фокус клавиатуры/tab/back,120/144+ DPI, forced native COM hang/crash/owner-death
matrix и late completion реальных navigations остаются UNVERIFIED. Process/module
проверка относится к фактическому WPF proof owner, не полному production desktop.

Два final native receipts доказывают обычный exit0 controller/proof и отсутствие
собственных survivors после release: runtime ledger4 identities, host ledger13.
Owned job fallback при отказах не превращает FAILED в PASS. Исходники/инструменты/
бинарники, raw receipt hashes и статусы отдельных запусков — в [receipt.json](receipt.json).
Новый handoff commit содержит только отчёт, а не изменения tested code.

## Legacy audit, режим и побочные эффекты

Read-only `Kesco.Lib.Win.Win/Web/ExtendedBrowserControl.cs`: WinForms WebBrowser/
IWebBrowser2; NavigateTo делает GET с NoHistory2, null POST/headers и промежуточным
about:blank. В audited electronic paths не найдены InvokeScript/ObjectForScripting/
window.external facade или explicit FEATURE_BROWSER_EMULATION writes.
`Kesco.Lib.Win.Document/Controls/DocControl.cs`: CreateEForm строит configured
doctype URL с docview=1/2, docid/parent/person/directory context; DocumentCompleted
обрабатывает текущий nonblank URL, id query и отдельную DB-проверку новой формы.
Browser refresh и business callbacks не переписывались; отсутствие usages в этих
путях не доказывает отсутствие script/modal/auth зависимостей у server pages.
Legacy printing/copy/WMI machinery не переносилось. Hashes двух read-only файлов
сохранены в receipt; ни DB workflows, ни URL construction не менялись.

Numeric modes7/8/11 относятся к RuntimeProof.exe. Режимы реального legacy process
и LegacyHost HTTP page не измерены: реальный gate закрыт. Read-only lookup
FEATURE_BROWSER_EMULATION для собственных LegacyHost.exe/RuntimeProof.exe не
обнаружил значений HKCU/HKLM. Setup/restore не требовались: writes0. Не менялись
HKLM/policy hives/security zones/OS/IE installation/certificates/credentials.
WinINet user cookies/cache/auth могут быть общими; их isolation не заявлена,
общий cache/cookies не очищался. Не создавались external bridge, plugins,
Silverlight launcher, x86 fallback или сторонний browser emulator.

IInternetSecurityManager/URL action hooks исследованы по первичным Microsoft docs;
универсальная resource veto ими не доказана. HTTP(S) URLMon replacement не
внедрялся: замена default transport потребовала бы отдельного доказательства
сохранения WinINet auth/cookie/TLS semantics. Следующий обязательный gate — native
resource boundary с redirect/frame/script/CSS/image/XHR/popup/download/scheme
negative tests **до** реального opt-in. Staging auth/real-form compatibility
проверяются только после этого gate.

## Первые отказы сохранены

Первый admission до session fix: InvalidOperationException / STAND_INVENTORY_UNREADABLE,
Category RUNNER_COMMAND_LINE_UNREADABLE; GUI не запускался. PID/stack в исходном
receipt не были сохранены. Поздняя read-only диагностика чужого runner не выдаётся
за PID исходного отказа. После исправления foreign-session exclusion доказано
двумя регрессиями, а current unreadable runner по-прежнему вызывает отказ.

Первый runtime negative timeout, busy same-session admission до завершения runner,
неверное WinForms top-level attachment, fixture IOException/preconnect accounting,
ошибка compilation shared fixture IO import и stale-binary попытка, а также
первое отсутствие MSHTML при Ready сохранены отдельно. Последнее исправлено
внутренним blank-document completion; старые receipts не удалены и не объявлены
успешными. Typed outcomes/artifact identifiers и hashes перечислены в receipt;
сырьё остаётся в TEMP, без pages/URLs/cookies/credentials/screenshots в Git.
