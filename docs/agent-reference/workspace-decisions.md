<!-- Detailed instructions extracted from AGENTS.md. Read only for the current task. Current root AGENTS.md and latest user decisions override historical wording below. Repository paths in code spans remain relative to the checkout root. -->

## Active workspace decisions and local tools (2026-09-30)

These user decisions govern this development checkout and take precedence over
older branch/publication instructions below:

- **Source folders (user requirement 2026-10-03):** organize every project under
  `src` by feature/subsystem. Keep a partial class and all `Type.*.cs` files together
  in a folder named for that type (for example Application/CatalogBrowser).
  Place related single-file contracts/services/models in the appropriate feature
  folder; avoid returning ordinary feature code to project roots. Entry points,
  assembly metadata and project configuration may remain at the root. Preserve
  assembly boundaries and namespaces when only reorganizing paths; update all
  source links and the migration registry. This is not the deferred Git submodule
  or history split. Follow the [source layout assignment](../source-layout.md).

- **MVVM throughout the project (user requirement 2026-10-02):** the presentation
  architecture is Model–View–ViewModel. This supersedes earlier MVC wording in
  this file and companion documents. Keep observable presentation state,
  validation, command availability, user-action orchestration, cancellation and
  command error state in framework-neutral `DocView.Presentation.Core` so a
  future Avalonia UI can reuse them. Views own only layout, bindings, input
  translation and framework-specific window/image/browser lifetime. Use portable
  commands with observed asynchronous execution; never depend on WPF CommandManager
  or Dispatcher in ViewModels. Domain/Application remain independent of UI.
  **Naming decision 2026-10-03:** name presentation state types and their source
  files `*ViewModel`, including partial files. Update construction, contracts,
  tests and documentation together. Stateless interaction orchestration and
  background coordinators use purpose-specific `*Service`/`*Coordinator` names;
  never label a technical worker a ViewModel solely to remove `Controller`.
  Naming must reflect the audited responsibility; renaming alone is not migration.
  No WPF/Avalonia controls or concrete providers may enter shared presentation APIs.
  Review these boundaries at every stage and maintain the
  [intermediate MVVM audit and assignment](../audits/mvvm-intermediate.md).
- **Cross-platform direction (user clarification 2026-10-03):** the application
  is planned to become cross-platform. WPF remains the current Windows UI;
  keep its future replacement by Avalonia independent of business/imaging code.
  New reusable image/annotation rendering must use a portable backend (SkiaSharp
  plus HarfBuzz), not GDI+/System.Drawing.Common. Existing Windows integrations
  remain explicit replaceable adapters; do not claim Linux/macOS readiness from
  a Windows build. Track RID/native libraries, fonts, OS integration and actual
  platform validation before cross-platform release. See
  [ADR 0009](../adr/0009-annotation-rasterizer.md).
- **Periodic formatting (user requirement 2026-10-02):** run `dotnet format`
  after coherent implementation increments and before local commits, then verify
  the result. Prefer `--no-restore --include` for changed C# files to keep routine
  formatting focused and avoid unrelated repository-wide churn. Formatting does
  not replace builds/tests; revalidate semantic changes and keep generated files,
  legacy reference code and transient artifacts out of this workflow.
- **Full-page rendition cache (latest user clarification 2026-10-03):** reliable bounded
  caching for repeat page opening from a thumbnail remains available, but is now
  temporarily disabled by default. This supersedes the earlier default-on decision.
  Enabling it requires an explicit startup override and valid source evidence. Provide an internal application
  configuration flag to disable it completely; do not add a UI/menu/settings
  toggle. Keep a separate bounded thumbnail cache and the current displayed frame.
  A hit must recheck current authority, exact image revision, effective rotation
  and physical source evidence; caching grants no access and never substitutes
  for database/file validation. Unknown/mismatched evidence means decode again,
  not reuse. No eager document-wide full-frame loading; lazy visible work remains
  mandatory. Bound entries/bytes, evict deterministically, cancel obsolete work
  and release references at session close. Disabled mode does not read/populate
  the full-page cache. Document config defaults and validation limits.
  Required contract/config details: [Full-page cache](../features/document-page-cache.md).
- **Executable diagnostics policy (user requirement 2026-10-03):** default logs
  reside directly beside the main executable, including a future self-contained
  single-file host. Use `AppContext.BaseDirectory`, never the working directory
  or extracted assembly location. The user's final policy supersedes one file
  per day: use a `yyyy-MM-dd` subdirectory for each local calendar day, shared
  size-rolled JSONL files (default 16 MiB) and fourteen-day retention. Keep all
  parts within retained days by default; fourteen days supersedes one week.
  Main executable accepts `--full-page-cache true|false`, `--log-directory` with
  an absolute local path, `--log-level` with a standard .NET level and
  `--debug-console`. Explicit CLI settings override JSON/environment; no cache UI
  toggle. The optional console receives Debug and higher through the same privacy
  filtering, on its own bounded nonblocking queue; it must not change the file
  threshold or stall UI/file logging. Finite observed shutdown remains mandatory.
  Sensitive data must never enter normal production logs, nor diagnostic console
  or email: no secrets/credentials, raw connection strings/exception messages,
  document/message contents or unnecessary personal names/contact details.
  **Mandatory .NET data-redaction approach (user requirement 2026-10-03):** use
  explicit data classifications (`Microsoft.Extensions.Compliance.Abstractions`),
  standard redactors (`Microsoft.Extensions.Compliance.Redaction`) and the
  supported logging integration (`Microsoft.Extensions.Telemetry`,
  `AddRedaction`/`EnableRedaction`) for classified logging parameters. Prefer
  source-generated, typed `LoggerMessage` events with fixed templates; classify
  sensitive parameters at their source and exclude unnecessary sensitive data
  altogether. Redaction must occur before formatting/queueing/sink publication,
  consistently for file, diagnostic console and production email, at every level.
  Unknown/unclassified arbitrary data must not be admitted by default; maintain
  reviewed safe event/field contracts. A `SensitiveNames` blacklist, regex or
  post-processing of written logs is only supplementary protection, never the
  primary policy or proof of safety. Do not log raw exception messages/Data or
  destructure request/document/config objects. Preserve safe error codes and
  method stacks. Test renamed/unknown fields, scopes, exceptions and all sinks;
  Debug must not bypass privacy. Official references:
  [Data classification](https://learn.microsoft.com/en-us/dotnet/core/extensions/data-classification),
  [Data redaction](https://learn.microsoft.com/en-us/dotnet/core/extensions/data-redaction),
  [Typed logging](https://learn.microsoft.com/en-us/dotnet/core/extensions/logging/source-generation).
  Implementation rationale and limits: [ADR 0008: data redaction](../adr/0008-data-redaction.md).
  Packaging must preserve isolated imaging/browser workers and their native
  dependencies; single-file intent does not authorize moving them into the UI.
  Follow [Logging assignment](../features/logging-assignment.md) and
  [Logging configuration and launch flags](../logging.md).
- **Mandatory execution source for every agent:** perform migration stages only
  according to the detailed assignments in
  [Full migration assignments B00–B20](../migration-agent-plan.md), supported by
  [Cross-feature legacy analysis](../legacy-business-analysis.md).
  The high-level migration list or a command name alone is not an implementation
  specification. Before implementation, identify the assigned Bxx/Bxx.yy scope,
  legacy sources, dependencies, business rules, layer responsibilities and
  acceptance criteria. If the assignment is incomplete or a sequence/scope change
  is needed, first update the detailed assignment and affected dependencies;
  then implement it. Record behavioral changes in the single DIV register before
  applying them. Do not silently omit, replace or invent tasks outside the plan.
  This rule applies to all agents and future sessions. It does not require a new
  user confirmation for work already authorized, and does not suspend the agreed
  cycle of complete stage logic, legacy visual alignment, tests plus simulator
  GUI, debugging, local commit and immediate continuation to the next ready stage.
- Write the new application from scratch in `C:\docView_migration\docView`, on
  local branch `codex/docview-rewrite`. Source folder structure may differ from
  legacy; preserve business behavior and recognizable UI structure/workflows.
- On 2026-10-02 the user deferred repository/history splitting and asked to resume
  business migration. Keep the current source layout until splitting is explicitly
  resumed. Its uncommitted preparation is preserved in the stash named
  `Deferred repository split preparation by user request 2026-10-02`; do not apply
  it during B08 work. No GitHub publication is authorized.
- On 2026-10-02 the user authorized a simulated accounting database in the local
  default MSSQLSERVER instance. `tools/Initialize-DocViewAccountingSimulator.ps1`
  creates only the explicitly marked `DocView_Accounting_Sim` fixture database;
  see [Accounting simulator](../accounting-simulator.md). This authorization
  does not permit DDL in the three imported legacy databases, production access,
  or enabling schema/column checks during builds.
- On 2026-10-02 the user deferred external Web.UserDialog and PersonDialog
  integration/baseline work. Continue local migration; keep their adapter seams
  and report unavailable external actions explicitly. Do not invent replacement
  HTML, auto-connect to production, or count these deferred windows as validated.
- **Web rendering and desktop/web bridge (user requirement 2026-10-02):**
  replace legacy WebControl-based electronic web forms with a modern browser
  implementation, for example a Chromium-based engine. Browser controls/runtime
  belong to separate adapters; business logic must not depend on WPF, WinForms,
  COM browser objects or the chosen engine. Preserve form navigation, validation,
  saving and error behavior in B10/B13, not merely page preview.
  Implement an HTTP listener hosted by DocView for exchange with web pages that
  select persons and employees. Provide a versioned, documented selection/result/
  cancellation/error protocol with correlation, bounded payloads, finite session
  lifetime, asynchronous processing and observed shutdown. Default binding is
  loopback only; require a session capability, explicit origin policy and ID
  validation against the captured authorized lookup context. A callback proposes
  values, never grants permissions or executes arbitrary desktop/database commands.
  Keep credentials and page contents out of responses/logs. Implement simulator
  and contract tests without production URLs. Previously deferred production URLs
  remain deferred; this does not block bridge implementation. Assignment and wire
  contract: [Desktop/web selection protocol](../integrations/desktop-web-selection.md).
  Browser engine decision 2026-10-02: the user selected **CefSharp/CEF** with its
  open BSD license. Use its WPF adapter, isolated from portable business contracts;
  do not introduce WinForms hosting. Track bundled Chromium servicing, runtime
  ownership and third-party notices. This decision does not validate production
  form URLs or authorize a silent fallback to the legacy WebControl.
  The user reaffirmed CefSharp on 2026-10-02 after allowing comparison with
  Microsoft WebView2: retain CefSharp unless a material advantage is established.
  Do not describe WebView2 as a more completely open-source product, or the whole
  bundled Chromium distribution as covered solely by CefSharp's BSD license.
  Browser lifetime/isolation and the comparison are recorded in
  [ADR 0004: Chromium adapter](../adr/0004-chromium-adapter.md).
  Support both return channels requested on 2026-10-02: HTTP for ordinary external
  browsers and CefSharp main-frame JS messages through private host stdio for the
  embedded browser. Stdio is private process IPC, not a browser standard or direct
  web-page access. Both channels use the same captured Application session, ID
  validation, permission checks and terminal/idempotency rules.
- **Current visual target: approximately 80% legacy similarity (user decision
  2026-10-02).** This supersedes earlier strict/near-identical visual acceptance
  requirements, including older statements in this file and migration documents.
  Preserve recognizable overall composition, major panels and their relative
  placement, command grouping, navigation and dialog sequence. Build GUI scenarios
  against those source workflows from the outset. Exact pixels, spacing, fonts,
  icons and control rendering are not current stage blockers. Modern WPF controls,
  C#-only visual trees, MVVM/layer boundaries, asynchronous work, lazy loading and
  virtualization remain mandatory. Record remaining visual differences and their
  validation status; do not claim a measured similarity percentage without an
  explicit measurement method. Source layout analysis plus inspected modern GUI
  checkpoints is sufficient for current approximate visual review when a matched
  legacy runtime screenshot is unavailable. A missing exact screenshot comparison
  alone must not keep B08 or another stage open. Functional correctness, business
  parity, authorization, finite GUI deadlines and owned resource cleanup are not
  relaxed by this visual tolerance. Matched legacy screenshots remain useful
  evidence when available; final polish is tracked separately.
  Main-window defaults (user decision 2026-10-02): open maximized to the monitor
  work area; allocate 25% of the available body width to the shared left navigation
  and document-list panels (proportional tracks 1:3 after splitters/optional side
  messages). Keep manual splitter resizing. The user's final 25% supersedes 30%.
  Dialogs retain their own sizes. This overrides source fixed-width defaults;
  see DIV-052 in the single divergence register.
  UI command images (user clarification 2026-10-02): preserve the original icon
  artwork as separate PNG files, but do not transfer legacy resource mechanisms.
  Package only used PNGs as ordinary WPF Resource and connect Image.Source through
  fixed pack URIs, with BitmapCacheOption.OnLoad, disposed streams and Freeze.
  Share frozen ImageSource instances, never Image visuals; use a fixed bounded
  command catalog. Preserve captions/tooltips, accessible names and AutomationIds.
  Never resolve arbitrary user paths/remote URIs as command resources. Do not use
  WinForms ImageList, RESX object deserialization, old resource assemblies or legacy
  extraction tooling in the new project. Image layout and wiring remain C#-only.
  See [WPF command images](../wpf-command-images.md) and DIV-056.
  Use [Mandatory legacy composition and GUI acceptance](../legacy-ui-composition.md)
  for the source layout map, current gaps and the form-by-form validation procedure.
  B09 picker call paths and implementation assignments are detailed in
  [Catalog lookup layouts](../features/catalog-lookup-layouts.md).
  B02.02 source call paths, ordering/display-profile contracts and acceptance
  are detailed in [Workspace list assignment](../features/workspace-list-assignment.md).
  B05.03 verified source paths, rule fields and implementation sequence are in
  [Folder rule assignment](../features/folder-rules-assignment.md). Its source
  authorization/automatic-routing audit is complete; implemented contracts, stand
  validation and production limits are in [Folder rules](../features/folder-rules.md).
  B05.04 restored shared-folder scope, server rights matrix and implementation
  acceptance are mandatory in [Shared-folder assignment](../features/shared-folders-assignment.md).
  Implemented shared scope, atomic grants/history, GUI and validation limits are in
  [Shared folders](../features/shared-folders.md).
  B10.02/.03 source analysis and content/archive/session/viewport/browser tasks
  are mandatory in [Document content assignment](../features/document-content-assignment.md).
  B11.01 property/country/person/signature/link call paths, server side effects,
  atomic-write contracts and acceptance are mandatory in
  [Document properties assignment](../features/document-properties-assignment.md).
  B11 automated/SQL/finite GUI evidence, test fixture ownership and production gates
  are recorded in [Document properties validation](../features/document-properties-validation.md).
  B13.01/a must precede B12 editing: use [Save protocol ADR](../adr/0007-document-save-protocol.md)
  and [Document save assignment](../features/document-save-assignment.md) for file/DB
  commit boundaries, actual receipts, unknown outcomes and recovery ownership.
  B12 page/editor/annotation migration must follow
  [Document editing assignment](../features/document-editing-assignment.md), including
  source-space geometry, metadata-only history, working-copy ownership and dirty guards.
  B12.02 binary blocks, encoding, view/output separation and stamp save prerequisites
  are mandatory in [Document annotations assignment](../features/document-annotations-assignment.md).
  Cross-platform annotation drawing remains behind a worker-only portable raster contract;
  follow [ADR 0009: annotation rasterizer](../adr/0009-annotation-rasterizer.md).
  The reopened B08 source search layout and condition-coordination assignment is
  [Legacy search layout](../features/search-legacy-layout.md); implement it
  before treating the remaining picker GUI entries as source-compatible.
  Its compiled source contracts and selection relationships are listed in
  [Search condition manifest](../features/search-condition-manifest.md).
- `C:\docView_migration\docView_old` is the unchanged legacy reference at
  `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`. Read its source and build it there.
  The new branch has no legacy source, binary dependencies or submodule gitlinks
  in its active source tree. Earlier revisions remain in Git history.
- Do not publish intermediate branches to GitHub, including an automatic
  `master` push during this intermediate stage. The pre-edit baseline tag
  `codex-baseline-20260930-125236` has already been published. Do not replace it.
- Within the selected migration area/scenario, continue implementation and
  validation without routine confirmation pauses. Commit completed increments
  locally and proceed to the next required step. The user subsequently authorized
  continuous work for ten hours (2026-09-30 19:33 UTC through 2026-10-01 05:33 UTC):
  during this window, immediately start the next planned scenario after completing
  one. Pause only for a genuinely mandatory unresolved user decision or at the
  end of that window; do not request routine confirmation at scenario boundaries.
- On 2026-10-01 the user superseded the earlier exact-legacy B04.03 decision:
  undo/redo must cover a whole user action and all actually changed placements
  of every affected document, including removals and end-work. Capture changes
  inside the write transaction; duplicate/no-op commands must not undo preexisting
  memberships. Incidental message reading is not part of placement history.
- B06.02 must reject sending when normalized text/recipient pairs produce no
  actual message; SendAndDel must not remove work in that case. Both approved
  business divergences are recorded in the single register `docs/legacy-divergences.md`.
- Continue along the migration plan without routine pauses. On 2026-10-01 the
  user explicitly reiterated: a local commit is a checkpoint, not a stop;
  immediately continue the next scenario and the stage's testing/debugging cycle.
  Do not end autonomous work merely because an implementation commit succeeded.
  On 2026-10-01 the
  user delegated decisions for **every DIV**, regardless of feature or stage:
  when a legacy divergence is identified, Codex may choose and implement its
  recommended option without waiting for separate user confirmation.
  Before applying it, record the next DIV and its decision in the single register
  `docs/legacy-divergences.md`: legacy source/behavior, the recommended replacement,
  reasons, consequences and validation status. Distinguish a Codex-selected
  decision under this delegation from an individually user-approved decision;
  do not present inferred legacy behavior or untested implementation as verified.
  Maintain the entry as implementation progresses. This authorization supersedes
  earlier requirements to stop for a DIV, ambiguous legacy behavior or an intentional
  behavior difference, including references to the next substantive decision below.
  It does not itself authorize database schema changes, restricted licenses,
  privileged machine-wide changes or actions outside the migration scope.
- The latest user instruction defines the cycle for each stage in
  **`docs/migration-agent-plan.md`** (user clarification 2026-10-02):
  **migration of all stage logic → align the visual composition with legacy →
  cover the stage with automated tests and simulator GUI scenarios → debug and
  complete validation → local commit → next stage without a routine pause.**
  Visual alignment is a separate required step after logic and before writing
  new stage tests/GUI scenarios; use the current approximately 80% legacy visual
  target and preserve business/architecture/performance requirements. This
  supersedes the earlier interpretation of postponing tests until all stages
  are implemented. Do not alternate every small implementation slice with
  new test-writing work before that stage's logic is complete. Existing
  tests remain in place; keep the application buildable. The user subsequently
  removed the lightweight column check from build operations. This sequencing overrides older test-first
  and adjacent-test-commit rules below. Deferred coverage remains required in the
  stage's testing phase; implementation completion does not establish verification
  or production readiness. Track implemented logic and pending coverage separately.
- GUI scenarios in the simulator belong to that same stage's testing phase:
  after completing its logic and legacy visual alignment, add/update automated tests and simulator GUI
  scenarios, run both, debug failures, and record actions, expected results and
  screenshot checkpoints. Do not interrupt each implementation slice with GUI
  scenario runs. Simulator success does not establish production integration parity;
  keep screenshots and transient automation artifacts out of Git as required below.
- Every GUI scenario must terminate even if it reaches an unhandled form state,
  an unexpected dropdown/dialog, or a window that stays open indefinitely.
  Define a finite overall deadline and a finite deadline for each action/state
  transition. A polling timeout alone is insufficient: UI Automation, native calls
  and diagnostic capture can also block. Run the scenario under an independent
  supervisor capable of terminating only its owned process tree. Never wait
  indefinitely for a menu to close, a control to become enabled, a form to close
  or a background operation to finish. At timeout, report failure (non-zero exit),
  record the last attempted action, expected and observed state, elapsed time and
  owned window/process identities; attempt screenshots/UIA inspection only with
  separate short deadlines. Diagnostic failure must not mask the scenario failure
  or delay cleanup indefinitely. Close gracefully within a finite deadline, then
  terminate remaining scenario-owned processes; never touch unrelated user windows.
  An open responsive window, partial progress or an unfinished scenario is not a
  pass. Include a reproducible stuck/unexpected-state failure scenario when changing
  the GUI runner or fixing a confirmed hang; verify bounded failure and cleanup.
  Before running an older unsupervised GUI script, adapt it to these contracts;
  an earlier successful run does not exempt it from finite-deadline supervision.
- B08 XML policy (DIV-008): first repair known legacy formats, then warn about
  invalid/unsupported conditions. Skip any unrepaired condition only after an
  explicit user confirmation for the reviewed query/mode; editing invalidates it.
  If no effective conditions remain, state clearly that confirmation runs an
  unrestricted search of authorized documents. Malformed whole XML must not be
  silently converted into an empty query. Keep found-set writes atomic (DIV-007).
- B08 work-criterion policy (DIV-009): both `находится в Работе` and `ВРаботе`
  preserve an explicit employee ID; empty means the current executing operator.
  Saved-query loading must not overwrite an explicit employee with the current
  one. Keep the existing authorized database views and diagnose invalid values.
- B08 distribution policy (DIV-010): fax means successful outgoing fax only,
  excluding email from the combined log view. Negative conditions use the exact
  same filters under NOT EXISTS. Keep schema and logs unchanged; validate each
  transport/employee/date/destination group together so broken subfilters cannot
  silently disappear. Record this approved correction in the single divergence register.
- B08 literal-search policy (DIV-011): preserve the original input string in XML,
  models and review. Do not replace punctuation/whitespace with words. Escape SQL
  LIKE metacharacters only in a separate provider parameter; SQL values must remain
  parameterized. Preserve the selected prefix/contains mode and symmetric negation.
  Default new conditions to contains; existing XML keeps its explicit/legacy mode
  (missing mode remains prefix). Do not rewrite stored queries to change the mode.
  Apply this rule to literal text search as further criteria are migrated.
- For B08 document title/number only, the user confirmed preserving legacy
  Cyrillic/Latin lookalike equivalence. Normalize the search copy, then escape it;
  retain the original input. This exception does not apply to destinations.
- DIV-012 also approves aligning title/number search-copy substitutions with the
  existing database function, including its European diacritic substitutions.
  Escape after normalization; change neither stored source text nor DB functions/schema.
- DIV-013 establishes a document-content invariant: a document must have at least
  an electronic form or an image. Absence of both is a database integrity violation,
  not a completed/incomplete status. Do not infer physical absence solely from a
  filtered UI result; preserve authorization when checking content existence.
  This does not authorize schema/trigger changes or automatic production-data repair.
  The metadata-only synthetic stand must be corrected before it represents valid
  completion scenarios. The user selected an integrity error with legacy display:
  keep matching documents visible, report missing content, do not abort or silently
  exclude damaged rows. The diagnostic is separate from completion classification.
- DIV-014 is approved: a document-level type-1 completion signature without an
  electronic form is also a database integrity violation. Show a specific error,
  retain legacy search results (including overlapping completion predicates), and
  do not repair/delete signatures or change the schema automatically.
- DIV-015 is approved: completion searches with multiple employees and mode=and
  require each employee's entire predicate. Correct the legacy missing-parentheses
  bug; keep OR as any employee, author identity semantics and other completion rules.
- DIV-016 is approved: free-search service words match whole tokens only and No.
  is a literal number marker, not a wildcard expression. Keep identifier fragments
  such as MOTOR-123 and NoA-123 intact and preserve the original input. Lexical
  recognition does not authorize guessing dates or changing catalog interpretation.
- DIV-017 is approved: recognize free-search dates only as dd.MM.yyyy or yyyy-MM-dd
  with calendar validation. Do not permute digits or substitute the current date.
  Other date-like fragments remain literal number candidates. Preserve original input.
- DIV-018 is approved: document-type searches union every explicit type/flag selection.
  A plain type must not discard the same type with descendants merely because it
  appears first. Preserve original XML and resolve catalog selections at execution.
- DIV-019 is approved: a missing selected type contributes no matches, including
  similar/descendant expansion. Other selections still union normally; an empty
  union matches nothing. Never drop the type condition and broaden the search.
- DIV-020 is approved: missing printed-form names are quantified separately.
  AND means every listed form is absent; OR means at least one is absent.
  An empty list retains the legacy test for absence of any positive printed-form ID.
- DIV-021 is approved: restore Image.Получено using existing fax logs/links and
  authorized images, Direction=1 without a status restriction. Do not recreate
  vwlogFax or depend on __ToDel__ objects. Include it in the future criterion editor.
- DIV-022 is approved: a missing storage selected with descendants contributes
  no matches. Keep the filter and atomic found-mode semantics; never reinterpret
  catalog/connection failures as an empty selection or repair the database.
- DIV-023 is resolved by the user's storage contract: only TIF/PDF are persisted
  in the database. JPEG and other formats may open locally but must be converted
  to TIF/PDF before database persistence. Keep legacy "both formats" search semantics;
  no narrower predicate or schema change is required for this clarification.
- DIV-024 is individually approved: message FromTo searches must match a sender
  from the first list AND a recipient from the second list in the same message.
  Correct the legacy duplicated-recipient predicate; preserve single-list searches.
- The user subsequently renewed this authorization beyond the earlier ten-hour
  window: complete B07, audit all implemented work from the first plan stage through
  the current one against this current AGENTS.md, fix findings, then immediately
  continue the next planned stage. Include replaceable UI/MVVM boundaries in the
  audit. Record evidence and unresolved limitations; pause only at a new substantive
  decision, not to request routine permission to continue after the audit.
- B07.01 recovery policy is conditionally approved in DIV-005 of
  `docs/legacy-divergences.md`: events plus a 60-second reconciliation while the
  window is active, through one asynchronous queue. DIV-006 subsequently clarifies
  that a new client SQL subscription adapter through existing DataAccess is approved.
  Subscription rows may change; schema, procedures, triggers and server UDP protocol
  must remain unchanged. The periodic check is still a narrow timer exception.
- B06.02 missing-recipient decision is approved: if any selected employee ID no
  longer exists, reject the whole message before writing and do not remove work.
  Already committed earlier messages remain committed. Maintain all approved
  business divergences in the single file `docs/legacy-divergences.md` (DIV-003).
- B05.02 covers active substitutions and work-operation permissions. The user
  explicitly moved shared folders to separate scenario B05.04: legacy loaders
  are disabled, so agree on restoration semantics before implementing them.
- The user explicitly confirmed that folder creation is owner-only, including
  child dialogs opened from document-work workflows. Substitution permits work
  operations on documents, but never creation of folders for the substituted
  employee. Enforce this in controllers and persistence, not just disabled UI.
  This resolves the contradictory legacy creation path; see DIV-004 in `docs/legacy-divergences.md`.
- The user authorized required development dependencies and a partial import of
  the supplied schemas. That import is complete with documented omissions; it
  does not authorize further schema redesign, CLR enablement or production links.
- Use Windows authentication for the local SQL stand where possible. Alternative
  credentials are User-scope environment variables `DOCVIEW_SQL_SERVER`,
  `DOCVIEW_SQL_USER`, `DOCVIEW_SQL_PASSWORD`; never print or commit their values.
- The user explicitly authorized synthetic employees/documents in the existing
  local database tables pending real database data. The DOCVIEW-TEST-v1 fixture
  contains 3 employees and 140 documents; its operator is bound to the current
  Windows SID. Use `tools/Initialize-DocViewStand.ps1` only on the dedicated stand;
  it refuses other populated datasets and changes no schema/trigger/login/role.
  The normal application continues using SQL when real data becomes available.
  See `docs/test-stand-data.md`; never merge synthetic records into a production restore.
- The approved data-access strategy is **ADO.NET + Dapper**. Database connection
  management, query execution and database-error handling must reside in a
  dedicated assembly, as specified under "Database execution assembly" below.
- The user delegates dependency selection to Codex: prioritize measured performance
  and open, permissive licenses. This supersedes older instructions to ask the user
  to choose between credible libraries. Compare relevant implementations on the
  same corpus, record performance/fidelity/ownership evidence and license notices,
  then select independently. Do not equate download popularity with performance.
- The user selected **PDFiumCore + LibTiff.NET in a separate worker process** for
  read-only preview. See ADR 0003 and the measured imaging workflow limitations.
- The user's large-file target means approximately **100 MB of compressed TIFF on
  disk**, not just a large expanded raster. The stress fixture has 200 pages and
  116,737,622 bytes. Keep file size, page count, pixel size and memory measurements
  separate; compare performance on the same corpus and verify unchanged pixels.
- Images and thumbnails must load lazily according to the visible viewport.
  Do not eagerly decode every page or thumbnail when a document/folder opens.
  Schedule visible items first; any near-viewport prefetch must have explicit,
  small limits. Cancel obsolete requests when items leave the viewport or the
  document changes, and reject stale completions. Bound decoder concurrency,
  pending requests and cache memory; evict offscreen items according to an explicit
  policy and release their resources. Keep scrolling/navigation responsive and
  show loading/error placeholders. Test viewport entry/exit, rapid scrolling,
  document switches, cancellation and memory bounds on large documents.
- Apply lazy visual loading everywhere it is compatible with the workflow, not
  only to images: document grids, trees, lists, tabs, detail panes and dialogs.
  Create expensive visuals and load their supporting data when they become
  visible or are explicitly requested. Virtualize and recycle item containers;
  keep prefetch/cache bounded and do not disable virtualization through layout.
  In particular, the document list in the left pane must virtualize rows and
  columns and fetch data in bounded pages rather than load the entire archive.
  Preserve selection, keyboard navigation and accessibility when recycling.
  Cancel obsolete asynchronous loads and ignore stale completions. Eager loading
  is acceptable only when a documented business or technical requirement needs
  it; justify the exception and its resource bound in the feature documentation.
- On 2026-10-01 the user also removed the lightweight table-column check from
  all build operations for now. Do not invoke it from MSBuild targets, restore,
  normal/incremental/rebuild/publish operations or another automatic build hook.
  Keep the standalone column-only tool and fixed original baseline available
  for an explicit manual check; do not automatically re-enable the gate.
  Full schema verification remains completely disabled: no `--full`, SMO
  comparison or full catalog fingerprint checks, including separate runs.
  This change does not authorize schema changes or regeneration of the expected
  baseline from the current database. Continue the stage migration cycle.
- The user authorizes downloading publicly available icons and PDF/TIFF samples
  when needed for the test stand. Verify suitable usage/redistribution rights;
  public availability alone is not a license. Keep a provenance/checksum manifest
  and use a small representative corpus. Do not commit downloaded binaries or
  screenshots automatically. Prefer synthetic fixtures where they meet the test.

### Canonical build and UI automation commands

Run from the development checkout in an unlocked interactive Windows session:

```powershell
dotnet build '.\Архив документов.sln'
dotnet test '.\tests\DocView.Tests\DocView.Tests.csproj'
.\tools\Invoke-DocViewUi.ps1 -Action self-test
.\tools\Test-DocViewShell.ps1
.\tools\Test-DocViewArchive.ps1
.\tools\Test-DocViewContent.ps1
.\tools\Test-DocViewNativeContent.ps1
.\tools\Invoke-DocViewUi.ps1 -Action list
```

The UI tool uses installed .NET 10 / WPF / Windows UI Automation, PrintWindow
and native mouse/keyboard input. No additional package or machine-wide driver
is needed. Production projects must not depend on this development tool.

For a selected process returned by `list`:

```powershell
$targetProcessId = 1234 # Substitute the actual DocView test process ID.
.\tools\Invoke-DocViewUi.ps1 -Action inspect -ProcessId $targetProcessId
.\tools\Invoke-DocViewUi.ps1 -Action screenshot -ProcessId $targetProcessId `
    -OutputPath "$env:TEMP\docview-checkpoint-01.png"
.\tools\Invoke-DocViewUi.ps1 -Action invoke -ProcessId $targetProcessId -AutomationId 'ActualControlId'
.\tools\Invoke-DocViewUi.ps1 -Action select -ProcessId $targetProcessId -AutomationId 'ActualSelectableId'
.\tools\Invoke-DocViewUi.ps1 -Action set-text -ProcessId $targetProcessId -AutomationId 'ActualInputId' -Text 'synthetic input'
.\tools\Invoke-DocViewUi.ps1 -Action key -ProcessId $targetProcessId -Key 'CTRL+A'
.\tools\Invoke-DocViewUi.ps1 -Action click -ProcessId $targetProcessId -X 100 -Y 160
.\tools\Invoke-DocViewUi.ps1 -Action drag -ProcessId $targetProcessId -X 100 -Y 160 -EndX 220 -EndY 160
```

Inspect first; prefer a unique AutomationId or Name and UIA patterns. Pass
`-WindowHandle` for a specific dialog. Mouse coordinates are physical pixels
relative to the outer window; log coordinate fallback explicitly. Targets are
restricted to executables in the two DocView checkouts. Native keyboard/mouse
input requires foreground ownership. Semantic UIA select/invoke/set-text and scoped
WM_CLOSE target only the verified window and need no global input. Close dispatch
must be followed by a bounded assertion of actual shutdown. Screenshots capture only the selected window. Never target other
applications or run overlapping input scenarios.

Default operation timeout is 20 seconds (`-TimeoutSeconds`, maximum 60). The
launcher terminates only its owned tool process tree on timeout. A successful
PrintWindow call does not prove nonblank rendering: inspect screenshot checkpoints.
Keep screenshots, request files and execution logs outside Git. Record scenario,
expected result, actions, checkpoints, success/failure and unexpected dialogs.
The synthetic tool test and development-shell check do not establish legacy parity.

See `tools/README.md`, `tools/DocView.UiAutomation/README.md`, `docs/README.md`
and `docs/database-import-result.md` for current scope and verification limits.
