# Kesco.App.Win.DocView

## Active workspace decisions and local tools (2026-09-30)

These user decisions govern this development checkout and take precedence over
older branch/publication instructions below:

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
  [intermediate MVVM audit and assignment](docs/audits/mvvm-intermediate.md).
- **Cross-platform direction (user clarification 2026-10-03):** the application
  is planned to become cross-platform. WPF remains the current Windows UI;
  keep its future replacement by Avalonia independent of business/imaging code.
  New reusable image/annotation rendering must use a portable backend (SkiaSharp
  plus HarfBuzz), not GDI+/System.Drawing.Common. Existing Windows integrations
  remain explicit replaceable adapters; do not claim Linux/macOS readiness from
  a Windows build. Track RID/native libraries, fonts, OS integration and actual
  platform validation before cross-platform release. See
  [ADR 0009](docs/adr/0009-annotation-rasterizer.md).
- **Periodic formatting (user requirement 2026-10-02):** run `dotnet format`
  after coherent implementation increments and before local commits, then verify
  the result. Prefer `--no-restore --include` for changed C# files to keep routine
  formatting focused and avoid unrelated repository-wide churn. Formatting does
  not replace builds/tests; revalidate semantic changes and keep generated files,
  legacy reference code and transient artifacts out of this workflow.
- **Full-page rendition cache (user clarification 2026-10-03):** reliable bounded
  caching for repeat page opening from a thumbnail is permitted and enabled by
  default for adapters that can validate cached source evidence. This supersedes
  the earlier request to disable it by default. Provide an internal application
  configuration flag to disable it completely; do not add a UI/menu/settings
  toggle. Keep a separate bounded thumbnail cache and the current displayed frame.
  A hit must recheck current authority, exact image revision, effective rotation
  and physical source evidence; caching grants no access and never substitutes
  for database/file validation. Unknown/mismatched evidence means decode again,
  not reuse. No eager document-wide full-frame loading; lazy visible work remains
  mandatory. Bound entries/bytes, evict deterministically, cancel obsolete work
  and release references at session close. Disabled mode does not read/populate
  the full-page cache. Document config defaults and validation limits.
  Required contract/config details: [Full-page cache](docs/features/document-page-cache.md).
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
  Implementation rationale and limits: [ADR 0008: data redaction](docs/adr/0008-data-redaction.md).
  Packaging must preserve isolated imaging/browser workers and their native
  dependencies; single-file intent does not authorize moving them into the UI.
  Follow [Logging assignment](docs/features/logging-assignment.md) and
  [Logging configuration and launch flags](docs/logging.md).
- **Mandatory execution source for every agent:** perform migration stages only
  according to the detailed assignments in
  [Full migration assignments B00–B20](docs/migration-agent-plan.md), supported by
  [Cross-feature legacy analysis](docs/legacy-business-analysis.md).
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
  see [Accounting simulator](docs/accounting-simulator.md). This authorization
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
  contract: [Desktop/web selection protocol](docs/integrations/desktop-web-selection.md).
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
  [ADR 0004: Chromium adapter](docs/adr/0004-chromium-adapter.md).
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
  See [WPF command images](docs/wpf-command-images.md) and DIV-056.
  Use [Mandatory legacy composition and GUI acceptance](docs/legacy-ui-composition.md)
  for the source layout map, current gaps and the form-by-form validation procedure.
  B09 picker call paths and implementation assignments are detailed in
  [Catalog lookup layouts](docs/features/catalog-lookup-layouts.md).
  B02.02 source call paths, ordering/display-profile contracts and acceptance
  are detailed in [Workspace list assignment](docs/features/workspace-list-assignment.md).
  B05.03 verified source paths, rule fields and implementation sequence are in
  [Folder rule assignment](docs/features/folder-rules-assignment.md). Its source
  authorization/automatic-routing audit is complete; implemented contracts, stand
  validation and production limits are in [Folder rules](docs/features/folder-rules.md).
  B05.04 restored shared-folder scope, server rights matrix and implementation
  acceptance are mandatory in [Shared-folder assignment](docs/features/shared-folders-assignment.md).
  Implemented shared scope, atomic grants/history, GUI and validation limits are in
  [Shared folders](docs/features/shared-folders.md).
  B10.02/.03 source analysis and content/archive/session/viewport/browser tasks
  are mandatory in [Document content assignment](docs/features/document-content-assignment.md).
  B11.01 property/country/person/signature/link call paths, server side effects,
  atomic-write contracts and acceptance are mandatory in
  [Document properties assignment](docs/features/document-properties-assignment.md).
  B11 automated/SQL/finite GUI evidence, test fixture ownership and production gates
  are recorded in [Document properties validation](docs/features/document-properties-validation.md).
  B13.01/a must precede B12 editing: use [Save protocol ADR](docs/adr/0007-document-save-protocol.md)
  and [Document save assignment](docs/features/document-save-assignment.md) for file/DB
  commit boundaries, actual receipts, unknown outcomes and recovery ownership.
  B12 page/editor/annotation migration must follow
  [Document editing assignment](docs/features/document-editing-assignment.md), including
  source-space geometry, metadata-only history, working-copy ownership and dirty guards.
  B12.02 binary blocks, encoding, view/output separation and stamp save prerequisites
  are mandatory in [Document annotations assignment](docs/features/document-annotations-assignment.md).
  Cross-platform annotation drawing remains behind a worker-only portable raster contract;
  follow [ADR 0009: annotation rasterizer](docs/adr/0009-annotation-rasterizer.md).
  The reopened B08 source search layout and condition-coordination assignment is
  [Legacy search layout](docs/features/search-legacy-layout.md); implement it
  before treating the remaining picker GUI entries as source-compatible.
  Its compiled source contracts and selection relationships are listed in
  [Search condition manifest](docs/features/search-condition-manifest.md).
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

## Project mission

Kesco.App.Win.DocView is a legacy Windows desktop document-management application
that is being used as the behavioral and business-logic reference for a new
implementation.

The primary objective is NOT merely to find and patch the current hang.

The primary objective is to deliver a production-capable modern application that:

- preserves the business logic and user-visible behavior of the legacy system;
- is architecturally clean and layered;
- uses modern .NET and Windows desktop technologies;
- remains responsive while processing large images, PDFs, TIFFs, files,
  printing, scanning, mail and database operations;
- is testable even when some production integrations are unavailable;
- can evolve without carrying forward unnecessary legacy implementation debt.

The legacy implementation is the source of truth for behavior until an explicit
replacement specification is approved.

## Legacy baseline

Current legacy application:

- C#
- WinForms
- .NET Framework 4.7.2
- Windows-only
- Main solution: `Архив документов.sln`
- Main application project:
  `Kesco.App.Win.DocView/Kesco.App.Win.DocView.csproj`
- Shared projects are independent Git repositories included as
  `Kesco.Lib.Win.*` Git submodules.
- NuGet uses legacy `packages.config`.
- `_Assemblies` contains legacy binary dependencies.

The legacy solution must remain buildable and usable as a behavioral reference
until the replacement has sufficient functional parity.

Do not silently change legacy behavior merely to simplify the new architecture.

## Target technology stack

The target implementation must use:

- C#
- .NET 10
- WPF
- Windows desktop
- SQL Server 2022 on the development/test stand
- SQL Server 2008 R2 compatibility for the SQL Server production provider
- architecture that also allows PostgreSQL as an alternative DBMS

The new implementation must not depend on WinForms.

### WPF without XAML

Do not use XAML for application UI layout.

Build the WPF visual tree programmatically in C#.

This includes:

- windows;
- dialogs;
- controls;
- layouts;
- styles required by application UI;
- bindings and command wiring where practical.

Do not introduce XAML views, XAML user controls or XAML resource dictionaries
as the normal UI construction mechanism.

If there is a compelling technical reason to use XAML for a specific isolated
case, stop and ask the user before doing so.

## Core modernization principle

Preserve behavior, not technical debt.

### Clean and optimized reimplementation

The user explicitly identifies the legacy implementation as **highly unoptimized
and potentially redundant**. Treat its source as evidence of existing business
rules and observable behavior, not as a template for new code, class structure,
algorithm choice or implementation size.

Implement the established business logic afresh with clean, minimal, maintainable
code and deliberate performance/resource management. Do not mechanically port
legacy methods, wrappers, repeated queries, duplicated calculations, intermediate
objects, full-buffer copies or redundant layers merely because they already exist.
Identify the purpose of each mechanism; consolidate, simplify or remove it when
its business purpose can be preserved without it. Avoid replacing old complexity
with speculative abstractions or unnecessary new infrastructure.

Prefer algorithms and data-access patterns that avoid unnecessary work, repeated
I/O, allocations and copying. Preserve lazy viewport loading, bounded concurrency
and memory, asynchronous execution and explicit ownership. Measure hot paths and
compare equivalent results before claiming a performance improvement.

Potential redundancy is a reason to investigate, not permission to discard
unexplained business rules, authorization checks, audit effects, error semantics
or document content. Record which behavior is retained and which obsolete
implementation mechanism is intentionally replaced. Verify the clean replacement
through business tests, parity scenarios and relevant performance measurements.
MVVM, assembly boundaries and the prohibition on unauthorized schema changes remain
mandatory; optimization must not silently change business behavior or image fidelity.

Legacy constructs such as:

- `Application.DoEvents()`;
- synchronous UI waits;
- blocking `Invoke`;
- ad-hoc background threads;
- static global state;
- direct database access from UI;
- UI-driven business logic;
- unmanaged resource ownership without explicit contracts;
- tightly coupled printing/scanning/mail/database code

must not be reproduced merely because the old application used them.

Before replacing a legacy mechanism, understand and preserve the business
behavior it implements.

## Target architecture

The new application must have explicit architectural boundaries.

### MVVM throughout development

Maintain **Model–View–ViewModel (MVVM)** in every migrated feature and subsequent
change. The latest user requirement supersedes the historical MVC requirement.

- **Model**: Domain entities/rules and Application use cases/ports, independent
  of any presentation framework.
- **ViewModel**: framework-neutral observable state, detached edit drafts,
  validation, command availability and commands, asynchronous orchestration,
  cancellation, progress/errors and navigation intent. Test without launching a
  UI runtime. Existing portable Controllers may keep their public names where
  they already serve this role, or remain services owned by a ViewModel.
- **View**: programmatic WPF windows/controls that bind state and commands.
  Event handlers may translate framework events, preserve focus/scroll/selection,
  and manage framework resources; business decisions and use cases belong to
  the ViewModel/Application. Window creation and ownership are UI adapters for
  neutral navigation requests, not a reason to put business policy in code-behind.

Commands must own and observe their asynchronous tasks, expose running/error
state, invalidate CanExecute through explicit state changes, and prevent accidental
duplicate writes. Do not use WPF CommandManager, Dispatcher, Window, BitmapSource,
RoutedEventArgs or controls in shared ViewModels. Pure Model code does not need
commands or property notifications. Keep database execution in its dedicated
assembly and platform integrations behind ports. Use the
[MVVM audit](docs/audits/mvvm-intermediate.md) for the current responsibilities,
required corrections and verification limits; audit these boundaries at every stage.

### Replaceable UI framework

The user requires the new implementation to allow a future replacement of WPF
with Avalonia UI or a comparable cross-platform UI framework. WPF remains the
current target; this requirement does not authorize a framework migration now.

- Keep business rules and use cases in Domain/Application, independent of any
  UI framework, dispatcher, control, window, binding or platform-specific event type.
- Keep presentation state, ViewModels and supporting services in the framework-neutral
  Presentation.Core assembly, targeting plain .NET. They must not reference WPF,
  Avalonia, WinForms or a Windows-only UI assembly. Test them without a UI runtime.
- Confine visual trees, styles, framework bindings, input/event translation,
  window/dialog lifetime, UI-thread dispatch and framework-specific image objects
  to the concrete UI assembly or its adapters. Expose required UI capabilities
  through small neutral contracts/delegates; do not leak Dispatcher, Window,
  DependencyObject, BitmapSource or equivalent framework types into shared contracts.
- Put navigation decisions, validation, permissions, workflows, asynchronous queues,
  cancellation and state transitions in shared services/controllers. Views render
  state and forward user intent; replacing a View must not require copying its
  business logic. UI-specific selection/scroll/layout mechanics remain in the View.
- Keep Windows-only integrations (printing, scanning, native IPC and OS services)
  behind separate adapters. Replacing the UI alone does not prove those integrations
  portable; document which additional adapters another platform would need.
- At each substantial change, review dependencies and API signatures for UI leakage.
  The intended migration boundary is replacement of Views, composition and UI adapters,
  with Domain/Application and framework-neutral presentation logic reused.

Do not add Avalonia dependencies, duplicate Views or speculative portability layers
now. Maintain the MVVM and assembly boundaries and introduce abstractions
where actual framework/platform dependencies need isolation.

At minimum separate the following responsibilities conceptually and normally
into separate projects/assemblies:

### Domain

Contains business concepts and rules that do not depend on WPF, SQL Server,
PostgreSQL, printers, scanners, filesystem APIs or network transports.

The Domain layer must not reference infrastructure or presentation projects.

### Application

Contains use cases, workflows and orchestration.

It may depend on Domain abstractions but must not contain WPF code or concrete
database/provider implementations.

Long-running operations must expose asynchronous APIs and cancellation where
meaningful.

### Presentation

WPF application and presentation-specific state.

Responsibilities include:

- windows and dialogs;
- commands;
- view state;
- user interaction;
- UI-specific formatting;
- navigation.

Presentation must call Application services rather than implementing business,
database or integration logic directly.

### Infrastructure

Concrete technical implementations such as:

- filesystem;
- process execution;
- OS services;
- configuration;
- logging sinks;
- persistence infrastructure;
- Windows-specific adapters.

### Persistence providers

Database access must be abstracted so that application/business code is not
coupled to one DBMS.

Provide separate provider-specific implementations when required.

The SQL Server provider must avoid SQL Server features unavailable in
SQL Server 2008 R2 unless an explicitly isolated compatibility strategy is
approved.

Development may use SQL Server 2022, but passing against SQL Server 2022 does
not prove SQL Server 2008 R2 compatibility.

A PostgreSQL provider must be possible without rewriting the Domain,
Application or WPF layers.

Do not select an ORM/data-access strategy with major architectural consequences
without user approval.

If ADO.NET, Dapper, EF Core or another option are all reasonable, present the
trade-offs and ask the user before choosing.

### Database execution assembly

The user has selected ADO.NET + Dapper. Do not reopen that choice unless a new
material constraint requires changing it.

The entry point for database connections, execution of SQL queries/commands
and stored procedures, and handling of database errors **must be implemented
in a separate project/assembly**. A helper class inside Presentation or a
business project does not satisfy this requirement.

This database execution assembly owns:

- creating, opening, closing and disposing connections;
- executing parameterized queries, commands and stored procedures through
  ADO.NET + Dapper;
- connection/command deadlines, cancellation and resource ownership;
- transaction execution/lifetime where a workflow requires it;
- centralized classification and handling of database errors;
- structured database diagnostics, without credentials, raw connection strings,
  document contents or sensitive parameter values.

Application-facing persistence providers keep provider-specific SQL, mapping
and business-operation contracts, and call the execution assembly. They must
not bypass it with direct connection opening, command execution or Dapper calls.
Domain, Application and WPF presentation must not open database connections,
execute SQL or interpret driver-specific exceptions. UI error presentation is
separate from database-error processing and uses database-neutral results/errors.
Error handlers must not mask the original failure, recursively call the same
database execution path, or report cancellation as a database fault.

The implementation may use [Clayzor.Lib.DALC](https://github.com/postnn/Clayzor.Lib.DALC)
as its starting point/reference, particularly its DbManager and centralized
error-handler boundary. Inspect the actual revision and record provenance,
license/NOTICE requirements and the adaptation decision before reusing code.
This permission does not automatically adopt every design choice of that library.
Adapt cancellation, connection/concurrency lifetime, error privacy and ownership
to this desktop application's contracts; do not import web/UI dependencies.
Keep SQL Server implementation details isolated so a PostgreSQL execution
implementation can be added without rewriting Domain, Application or WPF.

Automated tests must cover execution/error contracts, cancellation, timeouts,
disposal and transaction behavior as those capabilities are implemented.

### Imaging/document processing

Heavy image and document processing must be isolated from WPF and business
logic.

It must support efficient TIFF/PDF/image operations without blocking the UI.

Prefer streaming, bounded buffers, explicit ownership and reduced copying.

Avoid loading entire large documents into memory when a streaming/page-based
approach is practical.

### Integration adapters

External systems must be behind interfaces/adapters.

Examples:

- UDP notifications;
- printers;
- UDC integration;
- EWS/mail;
- scanners;
- DDE/native IPC;
- external processes;
- PDF virtual printers.

Production-specific technology must not leak into Application or Domain code.

### Testing and simulation adapters

Functionality that cannot be reproduced on the development stand must have a
testable simulator or substitute adapter.

Authorized examples include:

#### Database UDP notifications

Production may send UDP notifications from SQL Server using an extended stored
procedure backed by a native C library.

The development environment may replace the production source with a simulator
that emits equivalent UDP messages and timing patterns.

The simulator must preserve the message contract and allow:

- normal messages;
- bursts;
- duplicates;
- reordered messages where relevant;
- dropped messages;
- malformed messages;
- delayed messages.

#### UDC printer

The UDC virtual printer may be unavailable on the development stand.

Design printing through an abstraction.

Keep the production UDC adapter as a separate implementation if still required.

For development/testing, an additional PDF24-based implementation may be used
to emulate the output workflow.

The application must not hard-code PDF24 as if it were the production UDC
contract.

For any new external dependency that cannot be tested or realistically
simulated, stop and ask the user how it should be handled.

## Fully asynchronous runtime

### Event-driven processing through asynchronous queues is the default

Prioritize event-driven processing through bounded asynchronous queues for
background workflows and coordination. Producers enqueue actual events or work;
consumers asynchronously await available items and process them with consistent
state transitions. Do not drive these workflows with timer ticks or polling.

Keep timer use to the minimum justified by an actual time-based contract.
Do not use periodic timers or polling to coordinate work, discover completion,
refresh state after known events or repeatedly launch background operations.
Use primitives such as Channels with explicit ownership of producers and consumers.

For each queue define capacity/backpressure, ordering where required, duplicate
and stale-item handling, error observation, cancellation and shutdown/draining.
Use one owning consumer for state that requires serialized updates; introduce
bounded parallelism only where independent work can preserve the contract.
Queue processing must not block the UI thread or create unobserved tasks.

Timeouts/deadlines, deliberate debounce and externally required schedules remain
valid when documented; they must not become periodic substitutes for completion
signals. Document why any remaining timer is necessary, who owns/disposes it and
how callbacks cannot overlap, outlive shutdown or apply stale state.

The target runtime must be asynchronous end-to-end for operations that can
block or take significant time.

This is especially important because the application handles large files,
images, PDFs, TIFFs, printing, scanning, database operations and network I/O.

Rules:

- never block the WPF UI thread on long-running work;
- no `.Result`, `.Wait()`, `Task.Wait*`, `Thread.Sleep` or equivalent
  sync-over-async patterns on the UI thread;
- avoid synchronous `Dispatcher.Invoke` when asynchronous dispatch is
  sufficient;
- use `async`/`await` end-to-end;
- use `CancellationToken` for cancellable operations;
- propagate cancellation through layers;
- use explicit timeouts/deadlines for external dependencies;
- bound concurrency for CPU-heavy and I/O-heavy workloads;
- do not create unbounded fire-and-forget tasks;
- every background operation must have clear ownership and completion/error
  observation;
- use progress reporting where meaningful;
- preserve ordering only where the business contract requires it.

For CPU-heavy image work, offload computation from the UI thread and control
parallelism deliberately.

For producer/consumer workflows, prefer modern bounded primitives such as
Channels or other appropriate asynchronous queues when they fit the use case.

Do not mechanically wrap synchronous legacy APIs in `Task.Run` and call the
result asynchronous architecture.

First determine whether the underlying dependency has a genuine asynchronous,
streaming or isolated-worker design.

If multiple concurrency designs are viable and materially affect architecture,
ask the user before choosing.

## Performance requirements

Performance with large images and documents is a primary design concern.

When selecting algorithms or libraries:

- measure before assuming;
- minimize full-buffer copies;
- avoid unnecessary bitmap duplication;
- prefer page-wise/streaming processing;
- use pooled buffers where appropriate;
- make resource ownership explicit;
- dispose native/GDI/COM resources deterministically;
- keep UI virtualization in mind;
- avoid synchronous thumbnail generation on the UI thread;
- design caches with explicit size/eviction policies;
- use benchmarks for hot imaging paths.

Performance optimizations must not silently change image fidelity, document
content or business behavior.

## Open-source dependencies

Open-source libraries may be used.

Selection criteria include:

1. correctness;
2. performance, especially for large TIFF/PDF/image workloads;
3. maintenance activity;
4. Windows/.NET 10 compatibility;
5. predictable resource ownership;
6. license suitability;
7. security history.

Prefer permissive licenses such as MIT, BSD or Apache-2.0 when practical.

Do not introduce copyleft or otherwise restrictive licensing with significant
distribution obligations without explicit user approval.

If several libraries are credible choices, benchmark or compare them and ask
the user before committing the architecture to one.

## Database compatibility

Development/test DBMS:

- SQL Server 2022.

Production SQL Server compatibility target:

- SQL Server 2008 R2.

Possible future/alternative DBMS:

- PostgreSQL.

Do not use a SQL Server 2022-only feature in shared application behavior unless
there is a documented SQL Server 2008 R2-compatible alternative.

Keep provider-specific SQL and behavior inside provider-specific persistence
projects.

Application/Domain layers must use database-neutral contracts.

Do not assume identical SQL semantics between SQL Server and PostgreSQL.

Explicitly account for differences such as:

- identifiers and quoting;
- collations;
- case sensitivity;
- date/time semantics;
- identity/sequences;
- OUTPUT vs RETURNING;
- locking/isolation;
- temp objects;
- stored procedures/functions;
- transaction behavior.

If a business rule currently lives in a stored procedure or trigger, identify
that rule before deciding whether it remains in the DB or moves into
Application/Domain.

If there are multiple reasonable migration strategies, ask the user.

## UI design rules

WPF UI must be built programmatically in C#.

The UI layer must remain responsive.

Use:

- commands/actions;
- testable presentation state;
- dependency injection;
- clear ownership/lifetime of windows and dialogs;
- virtualization for large lists/grids where appropriate;
- asynchronous loading with cancellation;
- explicit busy/progress/error states.

Do not use modal dialogs as hidden synchronization mechanisms.

Do not use message pumping such as `DoEvents`.

Do not put SQL, filesystem, printing, scanning or image-processing business
logic directly in WPF event handlers.

## Visual compatibility and modernization of UI controls

During modernization, preserve the visual structure and interaction model of the
legacy application as closely as practical so existing users can recognize the
new application and retain their established workflows.

Preserve, unless there is a strong reason to change:

- overall window composition;
- major panels and their relative placement;
- document/tree/grid relationships;
- command grouping;
- navigation flow;
- dialog purpose and sequence;
- important keyboard/mouse interaction patterns;
- visual hierarchy of primary vs secondary actions.

Pixel-perfect cloning is not required when it would preserve obsolete
limitations, but intentional visual differences must be documented.

When the legacy UI uses obsolete, inefficient, poorly performing or unsuitable
controls/classes:

- replace them with modern WPF/.NET 10 alternatives;
- preserve the application's visual style and recognizable behavior;
- preserve business semantics and command placement where practical;
- improve responsiveness, virtualization, accessibility and large-data
  performance where the modern control permits it;
- do not reproduce a legacy control solely for visual fidelity when it causes
  architectural or performance problems.

For significant control replacements, document:

- the legacy control/class being replaced;
- the modern replacement;
- why the replacement is needed;
- differences in behavior or appearance;
- how visual/functional parity was validated.

Use baseline screenshots and automated screenshots on the Windows VM for
important windows and dialogs. Compare the baseline and modern versions during
development.

If there are multiple materially different UI redesign choices, or preserving
the old layout conflicts with a substantially better workflow, stop and ask the
user before choosing.

## Behavior preservation and parity

The new application must preserve the functional logic of the old application.

For each migrated feature:

1. locate the corresponding legacy behavior;
2. document inputs, outputs, side effects and error behavior;
3. identify dependencies and hidden state;
4. implement the new behavior through the modern architecture in migration-plan order;
5. after the planned logic migration is complete, write tests or reproducible
   validation scenarios for all migrated features;
6. in that testing phase, compare results against the legacy application;
7. record any intentional difference.

Do not remove a behavior merely because its purpose is unclear.

If a legacy behavior is ambiguous, follow the active delegation for every DIV:
record the evidence, uncertainty and recommended decision in
`docs/legacy-divergences.md`, then implement it within the authorized scope.

## Code documentation requirements

Complete and maintainable code documentation is a mandatory project requirement.

Documentation must focus primarily on:

- **why the code exists**;
- **what business or technical problem it solves**;
- **where and how it is used**;
- **which layer owns the responsibility**;
- **what calls it and what it calls**;
- **what side effects, external dependencies and invariants exist**.

Do not write comments that merely repeat the syntax of the code.

Bad documentation:

    // Increment counter
    counter++;

Useful documentation explains intent and context:

    // Counts the number of consecutive missed UI heartbeats.
    // The watchdog uses this value to decide when to request an external dump.
    // It must be reset only after the UI-thread callback actually executes.

### XML documentation

All non-trivial production code must have meaningful XML documentation.

At minimum document:

- public types;
- public members;
- internal types and members that form architectural or subsystem contracts;
- interfaces;
- service implementations;
- use cases;
- adapters;
- provider abstractions;
- commands;
- important models;
- complex private methods;
- extension methods;
- reusable helpers;
- synchronization/concurrency primitives whose role is not obvious.

Use `<summary>` to describe the purpose and responsibility, not merely restate
the member name.

Use `<param>`, `<returns>`, `<exception>`, `<remarks>` and other XML
elements when they add useful contractual information.

For important APIs, `<remarks>` should explain where the member is used and
how it participates in the larger workflow.

Example expectations for a service or use case:

- why the service exists;
- which application workflow calls it;
- whether it is called from WPF presentation, another application service,
  a background worker or an integration adapter;
- important prerequisites;
- side effects;
- transaction boundaries;
- error behavior;
- cancellation behavior;
- performance-sensitive behavior.

### "Where used" documentation

For important classes and methods, documentation must identify usage context.

This does not require maintaining a manually exhaustive list of every call site.
Instead describe the stable architectural usage, for example:

- "Used by DocumentOpenUseCase when a document is selected in the archive tree."
- "Called by the WPF document viewer when a page thumbnail becomes visible."
- "Production implementation of INotificationSource; replaced by
  SimulatedUdpNotificationSource on the development stand."
- "Used only during application shutdown to flush pending metadata changes."
- "Called from the SQL Server provider; PostgreSQL has a separate implementation."
- "Created by MainWindowCompositionRoot and shared for the application lifetime."

When usage is surprising, safety-critical or easy to misuse, reference the
specific owning workflow, class or entry point.

### Documentation by architectural layer

#### Domain

Document:

- business meaning;
- invariants;
- terminology;
- why a rule exists;
- which use cases rely on it.

Domain documentation must not describe infrastructure details as if they were
business requirements.

#### Application

For each use case/workflow document:

- user/business goal;
- entry point;
- main steps;
- participating domain concepts;
- called ports/interfaces;
- side effects;
- transaction boundaries;
- cancellation semantics;
- expected errors and recovery behavior;
- where the use case is initiated from Presentation or integration code.

#### Presentation / WPF

For every significant Window, dialog, reusable control and presentation model
document:

- its user-facing purpose;
- which workflow opens/creates it;
- important commands/actions;
- important state;
- asynchronous loading behavior;
- cancellation behavior;
- ownership/lifetime of child windows and resources.

Because UI is built without XAML, programmatic layout code must be structured
and documented so another developer can understand:

- what visual section is being created;
- why it exists;
- where it is attached to the visual tree;
- which commands/state it binds to.

Do not annotate every `Grid.RowDefinitions.Add(...)` or property assignment.
Document logical UI sections and non-obvious layout decisions.

#### Infrastructure and integrations

For each adapter document:

- external system being adapted;
- production purpose;
- where it is used;
- protocol/contract;
- timeout/retry behavior;
- thread/apartment requirements;
- resource ownership;
- failure modes;
- security/privacy considerations;
- whether a simulator/test implementation exists.

For substitutes such as PDF24 or simulated UDP notifications, clearly document
that they are development/test implementations and which production contract
they emulate.

#### Persistence providers

Document:

- provider responsibility;
- DBMS-specific behavior;
- SQL Server 2008 R2 compatibility assumptions;
- PostgreSQL differences where relevant;
- transaction/isolation requirements;
- stored procedure/function dependencies;
- mapping assumptions;
- why provider-specific SQL cannot be shared when that is the case.

For important queries/commands, document the logical operation rather than
copying SQL into comments.

#### Imaging and document processing

Document:

- ownership of images, streams, native handles and buffers;
- whether a method consumes, borrows, clones or returns ownership;
- expected document/page sizes;
- streaming vs buffering behavior;
- thread-safety;
- whether CPU-heavy work is expected;
- where the operation is used in the document workflow;
- fidelity or format assumptions.

Any API returning `Stream`, image objects, unmanaged resources or other
`IDisposable` values must make ownership explicit.

### Async and concurrency documentation

Every non-trivial asynchronous workflow must document:

- why it is asynchronous;
- which thread/context may call it;
- whether it captures or requires the UI Dispatcher;
- cancellation semantics;
- timeout/deadline semantics;
- concurrency limits;
- ordering guarantees;
- whether calls may overlap;
- who owns the returned/running Task;
- how errors are observed.

For Channels, queues, background services, timers and workers document:

- producer(s);
- consumer(s);
- capacity/backpressure;
- lifetime;
- shutdown behavior;
- retry behavior;
- duplicate/reordering expectations.

Locks, semaphores and other synchronization primitives must have a short comment
describing **what invariant they protect**, not merely that they are locks.

### Resource ownership documentation

Ownership rules must be explicit for:

- streams;
- images/bitmaps;
- TIFF/PDF documents/pages;
- pooled buffers;
- GDI/GDI+ resources;
- COM objects;
- native handles;
- database connections/transactions/readers;
- timers;
- subscriptions;
- temporary files.

Document who creates, owns and disposes the resource.

If ownership is transferred, state that explicitly.

If the caller must dispose a returned value, document that contract.

### Legacy parity documentation

When implementing a modern replacement for legacy behavior, document the
relationship to the legacy implementation.

For each migrated subsystem or significant feature record:

- legacy source class/method or workflow used as reference;
- behavior preserved;
- implementation details intentionally not preserved;
- known intentional differences;
- unresolved parity questions;
- tests/scenarios used to establish parity.

Do not copy obsolete implementation comments blindly into the new code.

Translate useful historical knowledge into current architectural terminology.

### Architecture and feature documentation

Code comments alone are not sufficient.

Maintain repository documentation for important architecture and workflows.

Use a `docs/` directory or equivalent repository documentation for:

- architecture overview;
- project/layer dependency rules;
- major workflows;
- integration contracts;
- persistence-provider strategy;
- imaging pipeline;
- asynchronous/concurrency model;
- simulation/test adapters;
- important architectural decisions.

For significant architectural decisions, create a concise ADR or equivalent
decision record containing:

- context;
- considered options;
- decision;
- reasons;
- consequences;
- constraints.

Do not create an ADR for trivial implementation choices.

### README requirements

Each major new project/assembly should have concise documentation describing:

- its responsibility;
- what layer it belongs to;
- what may depend on it;
- what it may depend on;
- main entry points/interfaces;
- where it is used;
- important test projects.

Avoid generic README text that does not explain the project's actual role.

### Documentation maintenance

Documentation is part of the implementation.

When code changes:

- update affected XML documentation;
- update architectural/feature documentation when behavior or contracts change;
- update usage descriptions when ownership/workflow changes;
- update legacy-parity notes when behavior intentionally diverges;
- update examples and tests referenced by documentation.

A task is not complete if its documentation describes the previous behavior.

Codex must review documentation impact as part of every substantial change.

### Documentation quality rules

Prefer concise but information-dense documentation.

Do not:

- generate boilerplate comments for every trivial property;
- restate obvious code;
- write speculative explanations as facts;
- document implementation details that are likely to become stale when the
  real contract is more stable;
- claim a usage path without verifying it.

Do:

- explain intent;
- explain non-obvious trade-offs;
- document constraints;
- document ownership;
- document where functionality participates in the system;
- link important behavior to tests or legacy parity scenarios when practical.

When the purpose or usage of existing legacy code cannot be determined with
reasonable confidence, stop and ask the user rather than inventing a
documentation explanation.

## Logging and observability in the application

Detailed operational logging is a design requirement.

User requirement (2026-10-02): all newly migrated logic must participate in the
common DocView logging engine. Inject standard `ILogger<T>`/`ILogger` through
composition into migrated use cases, controllers, persistence and integration
adapters. Record meaningful operation boundaries, outcomes, elapsed time,
cancellation and errors; propagate correlation through scopes across layers.
Do not create independent log files, static/global loggers or a separate logging
pipeline for each feature. Isolated worker processes report safe diagnostics to
their owning adapter, which uses the same engine. Pure Domain rules remain free
of logging dependencies; their owning Application workflow records the operation.
Logging integration and relevant failure/privacy validation are part of the
feature's migration acceptance. Configuration, lifecycle and collection contract:
[Common logging engine](docs/logging.md).

Production requirement (2026-10-02): the common engine must optionally send
formatted HTML error reports with the complete call stack/exception chain to
configured support mailboxes. Use standard SMTP/TLS and an asynchronous bounded
notification queue with duplicate suppression and rate limits. Default mail
threshold is Error/Critical; application production default is Information,
with Warning for noisy system categories. Enable mail only in an explicitly
configured Production environment; keep it disabled on the stand. SMTP passwords
belong only in environment/secret configuration. Email failures must remain in
the local common journal, without blocking UI or recursively sending errors.
HTML-encode all report data and preserve the privacy rules: stack frames are
authorized, credentials, document bodies and raw SQL/connection strings are not.
Do not send real test mail without an explicitly authorized destination.

Use structured logging with at least:

- Debug;
- Information;
- Warning;
- Error;
- Critical where appropriate.

Prefer standard .NET logging abstractions so concrete sinks can be changed.

Important operations should include:

- operation/correlation ID;
- start/end;
- elapsed time;
- outcome;
- relevant non-sensitive IDs;
- thread/task context where useful;
- dependency/provider;
- retry/attempt information;
- cancellation;
- exception chain.

Long-running operations must have timing information.

Warnings should identify degraded behavior, retries, fallback paths and
recoverable inconsistencies.

Debug logs may contain detailed development diagnostics but must still respect
privacy/security rules.

Do not log:

- passwords;
- tokens;
- raw connection strings;
- Authorization headers;
- document contents;
- email/message bodies unless explicitly approved;
- unnecessary personal data.

Logging itself must not be allowed to block critical application paths
indefinitely or replace the original exception.

## Codex progress reporting

User clarification (2026-10-02): standard logging levels belong to the DocView
application loggers, not to Codex's conversational messages. Do not prefix progress
updates with INFO, DEBUG, WARNING or similar logging labels. The structured
application logging requirements in the preceding section remain mandatory.

During autonomous work, report progress in plain language: meaningful findings,
implementation decisions, completed builds/tests and what remains to validate.
Clearly explain relevant environmental limitations, simulator use, compatibility
uncertainty and unavailable integrations. Include investigation details or timing
evidence when they help the user assess a finding; avoid transient execution noise.

Do not commit transient Codex execution logs unless the user explicitly asks.

Final task summaries must clearly distinguish:

- verified;
- inferred;
- simulated;
- untested.

## Windows test-machine permissions and UI automation

Codex may run on a dedicated Windows test VM with elevated privileges.

On that test stand, Codex is allowed to use GUI automation when needed for
development and validation.

Allowed capabilities include:

- capture screenshots of the application window;
- capture screenshots of relevant test dialogs/windows;
- move the mouse;
- click UI controls;
- perform drag/drop where required;
- type keyboard input;
- activate/minimize/restore windows;
- inspect UI Automation properties;
- repeat scripted UI scenarios.

Prefer Windows UI Automation or another deterministic automation mechanism when
available.

Mouse-coordinate automation is acceptable when a stable semantic automation
path is unavailable, but it must be logged and treated as less robust.

For each automated GUI scenario, record:

- scenario name;
- expected result;
- important actions;
- screenshot checkpoints;
- success/failure;
- unexpected dialogs or state.

Screenshots and transient automation artifacts should not be committed unless
explicitly requested.

Do not interact with unrelated user applications or data outside the dedicated
test scope.

For destructive system-wide operations, credential changes, firewall changes,
driver installation/removal or similar machine-wide changes, explain the action
and ask the user unless the task explicitly authorized it.

## Legacy investigation

The current legacy code contains historical patterns including:

- `Application.DoEvents()`;
- multiple background threads;
- `Control.Invoke`;
- `Control.BeginInvoke`;
- timers;
- synchronous waits;
- Windows message-loop interactions;
- native / COM integrations;
- long-running document and image operations.

When investigating existing behavior:

- inspect complete call paths;
- distinguish deadlock, blocking, starvation, reentrancy, livelock and long
  synchronous work;
- understand the business purpose before replacing the mechanism;
- use runtime evidence where static analysis is insufficient.

The purpose of the investigation is primarily to preserve behavior and inform
the new architecture, not to keep the old implementation indefinitely.

## ThreadReanimator diagnostic state

The legacy application contains `ThreadReanimator`.

The current audited source may intentionally have `ThreadReanimator.Start(...)`
disabled so that a natural hang can be captured without watchdog intervention.

Do not interpret the disabled call as source/deployment mismatch without
additional evidence.

Historically the watchdog may post Windows messages and therefore can disturb
the state being investigated.

For clean hang diagnostics:

- capture dumps before manual or watchdog recovery activity;
- record the exact intervention;
- capture again after recovery.

Do not re-enable watchdog recovery as an automatic fix without user approval.

## Mandatory test coverage for key logic

Key logic in the modernized projects must be covered by automated tests.

Tests are not optional documentation or cleanup work; they are part of the
implementation and part of the definition of done.

Coverage is scheduled after the complete planned logic migration, according to
the active user decision above. During the implementation phase, record coverage
debt and continue the next planned logic stage; do not mark unverified features as
verified or production-ready. The final testing phase must cover all required
logic and resolve regressions before the overall migration is considered complete.

### What must be covered

At minimum, automated tests must cover:

- Domain business rules and invariants;
- Application use cases and workflows;
- validation logic;
- state transitions;
- permission/authorization decisions implemented by the application;
- document lifecycle rules;
- image/document processing decisions that do not require visual inspection;
- persistence-provider mapping and transaction behavior;
- retry, timeout and cancellation behavior;
- concurrency-sensitive coordination logic;
- notification/message processing;
- simulator contracts;
- adapter behavior that can be tested without real production hardware;
- bug fixes for confirmed defects;
- legacy-parity behavior that is important to preserve.

Every confirmed defect fixed during modernization should receive a regression
test whenever it can be reproduced deterministically.

### Test levels

Use the appropriate level instead of forcing everything into unit tests:

- **Unit tests** for Domain and isolated Application logic;
- **Application/service tests** for orchestrated workflows using fakes/test
  doubles;
- **Integration tests** for SQL Server, PostgreSQL providers, filesystem,
  IPC/network adapters and other infrastructure;
- **Contract tests** to ensure multiple provider/adaptor implementations obey
  the same application-facing contract;
- **Simulator tests** for UDP notification sources, printer substitutes and
  other unavailable production integrations;
- **UI automation tests** for important end-to-end WPF workflows;
- **Performance/regression tests** for heavy TIFF/PDF/image operations when
  throughput, memory or latency is part of the contract.

Do not use UI automation as a substitute for testable Domain/Application logic.

### Testability is an architectural requirement

If important logic cannot be tested without launching WPF, connecting to a real
production database, or using unavailable hardware, treat that as an
architectural smell.

Move the behavior behind an appropriate abstraction unless doing so would change
a business contract or requires a user decision.

Domain and Application projects should normally be testable without:

- WPF;
- SQL Server;
- PostgreSQL;
- real network shares;
- printers;
- scanners;
- UDC;
- EWS;
- production UDP senders.

### Test naming and documentation

Tests must make the protected behavior understandable.

Test names should express:

- scenario/precondition;
- action;
- expected behavior.

For non-obvious tests, add a short comment or XML/test documentation explaining:

- why the behavior matters;
- which production/legacy workflow it protects;
- which defect or business rule it prevents from regressing.

When a test establishes parity with the legacy implementation, record the
legacy reference or scenario being preserved.

### Coverage expectations

Do not optimize for a meaningless global percentage.

Coverage must be risk-based.

Critical business logic and concurrency/state-management logic should have high
behavioral coverage, including:

- normal path;
- boundary conditions;
- invalid input;
- cancellation;
- timeout;
- dependency failure;
- retries;
- duplicate/out-of-order events where relevant;
- partial failure;
- concurrent/reentrant requests where relevant.

Generated code, trivial property accessors, simple DTO storage and framework
plumbing do not require tests solely to increase a percentage.

When practical, collect code-coverage reports as a diagnostic metric, but do not
treat the percentage itself as proof of correctness.

### Changes and tests

For every substantial implementation change, Codex must report:

- which tests were added or changed;
- which behavior they protect;
- which tests were executed;
- their result;
- which required scenarios could not be tested.

A substantial code change is not complete if key logic was added or changed
without corresponding tests, unless testing is currently impossible.

For the user-authorized implementation phase, this is a final acceptance rule,
not a prerequisite for proceeding to the next migration stage. Report deferred
tests explicitly; an implementation checkpoint may be committed before its tests.

If testing is impossible or there are materially different ways to test the
behavior, stop and ask the user according to the mandatory stop-and-ask rules.

During the subsequent testing phase, group tests by the migrated logic they
validate and link them to its implementation/scenario. Separate implementation
and later coverage commits are authorized by the user's migration order.

## Development/test stand data and database constraints

The dedicated Windows development/test stand has constraints that Codex must
handle proactively.

### Local development databases

The development databases are expected on `localhost`:

- `Документы`;
- `Справочники`;
- `Инвентаризация`.

These databases may not be available at the beginning of the modernization
work. Do not invent schemas while they are unavailable.

When the databases become available, Codex must inspect and document their
actual schemas before implementing provider logic that depends on them.

The schema inspection should include, as relevant:

- tables and columns;
- primary/foreign keys;
- indexes;
- views;
- stored procedures;
- functions;
- triggers;
- constraints;
- relevant SQL types;
- relationships used by DocView;
- permissions/security model needed by the application;
- image/archive path configuration stored in `Документы`.

Record important schema observations in repository documentation rather than
leaving them only in transient task output.

### Database permissions and prohibited schema changes

On the test stand, Codex may have elevated or full database permissions. Those
permissions are for inspection, testing and test-data management.

**Database structure changes are prohibited unless the user explicitly changes
this rule.**

Do not perform or generate migrations that modify the existing test database
structure.

Without explicit user approval, do not execute:

- `CREATE`, `ALTER` or `DROP` for application tables;
- schema changes to columns or data types;
- new/changed constraints;
- new/changed indexes;
- new/changed views;
- new/changed stored procedures;
- new/changed functions;
- new/changed triggers;
- destructive schema migrations.

If modernization requires a schema change, stop and ask the user. Provide the
reason, alternatives and compatibility impact, but do not apply the change.

### Test data permissions

Test data may be created, changed or deleted as needed on the dedicated
development databases.

Codex may:

- insert/update/delete test records;
- create realistic test documents and relationships;
- create application users/persons/accounts needed for test scenarios;
- prepare edge-case datasets;
- reset or reseed test data where safe;
- create test cases for permissions and roles.

Before destructive bulk data changes, create or document a recoverable test-data
baseline when practical.

Do not treat permission to change test data as permission to change production
data or database structure.

### Image archive is initially incomplete

The test stand does not initially contain the image/PDF/TIFF files referenced by
DocView records.

Paths to image archive directories are stored in the `Документы` database.

Once `Документы` is available, Codex must:

1. inspect the relevant database configuration/records to determine the archive
   paths and expected file organization;
2. create the required archive directories on the test stand when safe;
3. populate the test archive with a **reasonable, development-focused** corpus
   of TIFF and PDF files sufficient to exercise the implemented features;
4. update/create test records as needed so database references point to the
   prepared test files;
5. verify that legacy and modern builds can access the intended test corpus.

Do not populate the archive excessively. The goal is representative coverage,
not a massive document collection.

### Test image/document corpus requirements

When sample files are not already available, Codex may obtain suitable TIFF and
PDF files from the Internet for the dedicated test stand.

Prefer:

- public-domain files;
- openly licensed sample/test documents;
- vendor/project sample files explicitly provided for testing;
- generated synthetic documents;
- self-generated TIFF/PDF fixtures.

Avoid downloading or retaining:

- confidential documents;
- personal data;
- copyrighted commercial documents without a suitable license;
- files from untrusted sources when equivalent safe fixtures can be generated.

The test corpus should be intentionally varied where relevant, for example:

- single-page TIFF;
- multi-page TIFF;
- black-and-white/bi-tonal TIFF;
- grayscale TIFF;
- color TIFF;
- different resolutions/DPI;
- compressed TIFF variants supported by the selected imaging stack;
- small and moderately large page dimensions;
- single-page PDF;
- multi-page PDF;
- scanned/image-only PDF;
- text/vector PDF where relevant;
- rotated pages;
- files large enough to expose memory/performance problems;
- a small number of malformed/truncated files when needed for error handling.

Add only the quantity and file sizes actually useful for development and
performance validation. "Without fanaticism": expand the corpus when a feature
or bug requires it, not speculatively.

Where practical, generated or redistributable fixtures used by automated tests
should be reproducible by scripts. Large or externally sourced binary fixtures
should not be committed to Git unless their license, size and repository impact
have been reviewed.

### Archive/data provenance

Maintain a small manifest for externally downloaded or generated test files when
they become part of repeatable development scenarios.

Record:

- source or generation method;
- license/status when externally sourced;
- file type;
- purpose/scenario;
- checksum when useful;
- whether the file is safe to redistribute/commit.

If the database is unavailable, the archive path contract is unclear, or
different ways of mapping test files to legacy records would materially affect
behavior, stop and ask the user instead of inventing the production contract.

## Testing strategy

Use automated testing at multiple levels.

### Unit tests

Domain and Application logic should be testable without WPF or real external
systems.

### Integration tests

Test provider-specific implementations against controlled services/databases.

### Simulator tests

Use explicit simulators for unavailable production dependencies such as UDP
notification sources or UDC printing.

### UI tests

Use the dedicated Windows VM and UI automation.

Capture screenshots where visual verification is useful.

### Performance tests

Create repeatable benchmarks/soak tests for:

- TIFF/PDF loading;
- page switching;
- zoom/rotate;
- image conversion;
- thumbnail generation;
- large grids;
- save/export;
- printing;
- filesystem/network operations.

### Compatibility tests

SQL Server-specific tests must include compatibility assumptions for SQL Server
2008 R2.

PostgreSQL provider tests must be independent from SQL Server-specific SQL.

## Mandatory stop-and-ask conditions

Apply the active every-DIV delegation above before these older conditions.
A documented DIV and its recommended decision do not require a separate pause;
independent restrictions on scope, schema, licensing and machine-wide actions remain.

Stop and ask the user before continuing when:

- functionality cannot be tested or meaningfully simulated;
- there are multiple materially different architectural solutions;
- a library choice has long-term architectural/licensing implications;
- behavior in the legacy application is ambiguous;
- a proposed change intentionally alters user-visible or business behavior;
- data ownership or transaction semantics are unclear;
- an external integration contract is unknown;
- a DBMS-specific strategy would constrain future PostgreSQL support;
- a workaround would become production architecture;
- a privileged machine-wide change is required and was not already authorized.

Do not silently choose among substantially different options just to keep an
autonomous task moving.

When asking, provide:

- the decision to make;
- 2–4 realistic options;
- trade-offs;
- your recommended option;
- what work is blocked by the decision.

## Modernization workflow

Use the [migration plan](docs/migration-plan.md) as the maintained cross-feature
implementation index. Every agent must execute its stages **only according to**
the [detailed migration assignments](docs/migration-agent-plan.md), with the
[legacy business analysis](docs/legacy-business-analysis.md) as source evidence.
Amend an incomplete assignment before implementing it; do not substitute an
ad-hoc plan inferred only from the high-level index. Companion documents are:

- [Implementation ledger](docs/migration-progress.csv): scenario status,
  dependencies, implementation, tests and evidence.
- [Command coverage](docs/migration-command-map.csv) and
  [context coverage](docs/migration-context-map.csv): legacy entry points mapped
  to migration scenarios, including outstanding work.
- [Legacy parity plan](docs/parity-plan.md): comparison scenarios and acceptance
  evidence; stand verification alone does not establish production parity.
- [Approved legacy divergences](docs/legacy-divergences.md): the single register
  for intentional business-behavior differences and user decisions.
- [Architecture](docs/architecture.md) and
  [documentation index](docs/README.md): layer boundaries, feature contracts,
  architectural decisions, test-stand constraints and validation tools.
- [Stages 0–4 audit](docs/audits/stages-0-4.md): compliance findings, fixes and
  verification limits for the review requested after B07.

Before starting a new feature, identify its Bxx area, dependencies and acceptance
criteria. Update its status and linked feature documentation at each completed
stage. Keep UI commands, contexts, hidden event/timer behavior and database side
effects in the coverage inventory. Do not equate a locally tested subset with
complete legacy parity or silently pick unrelated features without updating the plan.

Execute each assigned stage according to `docs/migration-agent-plan.md` in three
ordered phases: first complete that stage's planned logic with architecture and
behavior documentation; then align its visual composition with legacy at the
current approximately 80% target; only then cover it with automated
tests, integration/simulator scenarios, simulator GUI and performance validation
as applicable, and debug failures before starting the next stage. Retain existing
coverage and keep the solution buildable throughout. New coverage work must not
interrupt the logic phase merely because one small feature slice is implemented.
Database schema/column checks remain excluded from build operations as specified
in the active workspace decisions. A local commit is a checkpoint, not a stop.

For a substantial feature or subsystem:

1. discover and document current legacy behavior;
2. identify business rules separately from implementation details;
3. identify external dependencies;
4. define target layer boundaries;
5. identify what can be automated or simulated;
6. propose architectural alternatives if there is more than one serious option;
7. obtain user decision where required;
8. implement modern async code and complete the selected stage's detailed logic assignments;
9. after that stage's logic and legacy visual alignment are complete, create tests/fixtures/simulator GUI scenarios
   for behavioral parity across its migrated features;
10. in that testing phase, validate on Windows;
11. validate performance where relevant;
12. compare with the legacy application;
13. document intentional differences;
14. keep commits logically isolated.

## Large autonomous tasks

For broad autonomous work:

- divide work into coherent stages;
- keep the repository buildable at meaningful checkpoints;
- do not mix unrelated architectural changes in one commit;
- separate instrumentation from behavioral changes;
- separate provider implementations from provider-neutral contracts;
- self-review each significant diff;
- keep builds working; schedule comprehensive test execution in the testing phase,
  using existing targeted regression checks during implementation when needed;
- use GUI automation when a real behavioral check is valuable;
- produce detailed INFO/WARNING/DEBUG progress;
- stop for mandatory user decisions.

A broad instruction such as "modernize this subsystem" does not override the
mandatory stop-and-ask conditions.

## Codex workspace, baseline tags and branch discipline

Before Codex starts any implementation work that can modify the repository, it
must create a recoverable baseline of the exact state it is about to change.

### Mandatory baseline tag before work

Before the first edit:

1. verify the repository and all required submodules are at the intended
   revisions;
2. verify and report the current branch and HEAD commit;
3. verify whether the working tree is clean;
4. create an annotated Git tag pointing to the exact pre-work parent HEAD;
5. push that tag to the remote before making code changes;
6. record the tag name and commit SHA in the task log.

The tag is the rollback/reference point for the entire autonomous work session.

Use a descriptive unique tag name that identifies the Codex baseline and avoids
overwriting an existing tag, for example:

    codex-baseline-YYYYMMDD-HHMMSS

Do not move, reuse or overwrite an existing baseline tag.

If the repository is dirty, the intended revision is ambiguous, a required
submodule commit is unavailable, or the tag cannot be pushed, stop and ask the
user before modifying code.

For work that changes submodules, record the exact submodule SHAs represented by
the baseline parent commit. If a submodule itself will be edited, create and push
an equivalent baseline tag in that submodule before changing it.

### Separate baseline and development directories on the Windows VM

On the dedicated Windows development VM, Codex must keep two physically
separate working directories:

1. **Baseline/reference copy**
   - contains the old/original project state used for comparison;
   - remains unchanged during development;
   - is used for behavior comparison, screenshots, regression checks and
     reference builds.

2. **Development copy**
   - is the only copy where Codex may edit source files;
   - contains the active development branch and commits;
   - may be rebuilt, cleaned and modified as required by the task.

Do not develop directly in the baseline/reference directory.

Do not use one directory with uncommitted file switching as a substitute for the
two-copy requirement.

The baseline copy should be checked out at the baseline tag or exact baseline
commit and should not be advanced automatically while the current migration or
implementation stage is in progress.

When comparing old and new behavior, state explicitly which directory/build is
the baseline and which is the development build.

### First commit and master branch

After the first implementation commit has been created successfully in the
development copy, Codex must create a branch named `master` pointing to that
first commit and push `master` to the remote.

Requirements:

- do not delete or rewrite the existing `main` branch automatically;
- do not force-push `master`;
- if `master` already exists, do not move it silently;
- if an existing `master` points somewhere else, stop and ask the user;
- record the first implementation commit SHA and the resulting `master` branch
  state in the task log.

Subsequent branch strategy may evolve, but changing the repository default
branch or deleting `main` requires explicit user approval.

## Git submodules

Directories named `Kesco.Lib.Win.*` are independent Git repositories included
as submodules.

The parent repository records exact submodule commit SHAs.

When changing a submodule:

1. identify the affected repository;
2. work on an appropriate branch;
3. make logically isolated commits inside that submodule;
4. validate the submodule change;
5. push/publish the submodule commit;
6. update the parent gitlink in a separate parent commit;
7. report both commit sets.

Never create a parent commit that points to an unpublished submodule commit.

Do not run `git submodule update --remote` unless explicitly requested.

For analysis, always use the exact gitlink SHA unless the user explicitly asks
to compare against a newer submodule revision.

## Legacy authoritative build

The legacy baseline build is Windows Visual Studio/MSBuild.

Known-good legacy build:

    & "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" `
        '.\Архив документов.sln' `
        /restore `
        /p:RestorePackagesConfig=true `
        /p:Configuration=Debug `
        /m

The exact Visual Studio path may differ; use `vswhere.exe` when required.

Do not claim legacy build success unless it was actually built in an
authoritative Windows environment.

## Modern authoritative build

The modern implementation must build using the installed .NET 10 SDK on
Windows.

As the modern solution/project structure is introduced, document and maintain a
single canonical build/test command for it.

Do not delete the legacy build instructions until the legacy baseline is no
longer needed for behavioral comparison and the user explicitly approves that
transition.

## Security

Never add secrets to the repository.

Do not introduce:

- passwords;
- production connection strings with credentials;
- API tokens;
- SSH private keys;
- cloud credentials;
- domain credentials.

Use test credentials/secrets through approved secret storage or environment
configuration.

If existing suspicious credentials are discovered, report them and avoid
reproducing their values unnecessarily.

## Definition of success

The project is successful when the modern application:

- is functionally compatible with required legacy behavior;
- is implemented on WPF and .NET 10;
- does not depend on XAML for UI layout;
- has clear architectural layers;
- uses asynchronous, cancellable runtime workflows for long operations;
- remains responsive with large files and images;
- supports SQL Server while preserving SQL Server 2008 R2 production
  compatibility;
- can add/use a PostgreSQL persistence provider without rewriting business/UI
  layers;
- isolates external integrations behind adapters;
- can simulate unavailable production integrations on the test stand;
- has detailed structured diagnostics;
- is testable using automated and GUI-driven scenarios;
- has known and measured performance characteristics;
- does not silently lose business logic from the legacy application.
