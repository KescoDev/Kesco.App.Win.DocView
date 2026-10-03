<!-- Detailed instructions extracted from AGENTS.md. Read only for the current task. Current root AGENTS.md and latest user decisions override historical wording below. Repository paths in code spans remain relative to the checkout root. -->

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

Use the [migration plan](../migration-plan.md) as the maintained cross-feature
implementation index. Every agent must execute its stages **only according to**
the [detailed migration assignments](../migration-agent-plan.md), with the
[legacy business analysis](../legacy-business-analysis.md) as source evidence.
Amend an incomplete assignment before implementing it; do not substitute an
ad-hoc plan inferred only from the high-level index. Companion documents are:

- [Implementation ledger](../migration-progress.csv): scenario status,
  dependencies, implementation, tests and evidence.
- [Command coverage](../migration-command-map.csv) and
  [context coverage](../migration-context-map.csv): legacy entry points mapped
  to migration scenarios, including outstanding work.
- [Legacy parity plan](../parity-plan.md): comparison scenarios and acceptance
  evidence; stand verification alone does not establish production parity.
- [Approved legacy divergences](../legacy-divergences.md): the single register
  for intentional business-behavior differences and user decisions.
- [Architecture](../architecture.md) and
  [documentation index](../README.md): layer boundaries, feature contracts,
  architectural decisions, test-stand constraints and validation tools.
- [Stages 0–4 audit](../audits/stages-0-4.md): compliance findings, fixes and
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
