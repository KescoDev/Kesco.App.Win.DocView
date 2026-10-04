<!-- Detailed instructions extracted from AGENTS.md. Read only for the current task. Current root AGENTS.md and latest user decisions override historical wording below. Repository paths in code spans remain relative to the checkout root. -->

## Development/test stand data and database constraints

04.10.2026: user authorized dedicated SMB shares on this VM and component setup
if needed. Existing SMB2/3 is enabled; no SMB1/firewall changes are needed for the
planned loopback stand. Use the [isolated SMB setup and verification contract](../smb-test-stand.md).
The user ran elevated setup; actual loopback UNC create/write/flush/read/rename/delete
passed from the ordinary terminal. Details/limits are in that stand document.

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

#### Ordinary-stamp GUI fixture

`tools/Test-DocViewStamps.ps1 -RegularCatalog` creates or reuses exactly one
`DOCVIEW-TEST-v1: GUI stamp` catalog row and employee-1 placement ACL, only after
checking localhost Developer Edition, all 140 synthetic document markers,
current-SID employee and the exact synthetic PDF/archive identity. Artwork is
generated RGB24 BMP (64×64, 300 DPI); existing caption/bytes/flags/ACL must match.
Setup uses a transaction and constraint-checking bulk copy without FireTriggers
for this synthetic catalog insertion only. The source catalog trigger prohibits
DELETE and hard-codes historical administrator logins; the reusable stand fixture
is intentionally retained. No trigger/schema changes or catalog-administration
parity are implied. GUI placement, history and removal execute original triggers;
the parent cleans only its exact newly created signature rows even on timeout.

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
