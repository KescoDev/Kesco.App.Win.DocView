# B13 — standalone catalog authority and exact save state

Assignment05.10.2026 before the next logic slice. Apply alongside
[source save routes](document-save-routes-analysis.md),
[server-file simulator](document-save-simulator-assignment.md),
[private storage](document-save-private-catalog-assignment.md) and
[whole save workflow](document-save-assignment.md). Native master/CAS remains gated.

## Identity and private mapping

One durable catalog ID, configured actor/archive/normalized stand-root binding,
monotonic revision and next document/image counters. Explicit simulator read context
also preserves monotonic person-role/signature row counters; deleted row IDs cannot
be reused to manufacture an equal later revision. These are private simulator
fields, never new columns/writes in SQL Server.
captures catalog GUID and actor; overlapping integer IDs never make native SQL
origins valid. Only same-catalog contexts may authorize target/source/link IDs.
Local client input has no archive identity. No implicit native reader/finalizer,
Work/settings/message action or native dirty checkpoint may receive simulator IDs.

Strict private JSON mapping over the opaque store: bounded documents/images,
operation intents, persons/links/fax facts and complete canonical property/image
revisions. Reject unknown fields/enum values/default arrays/duplicate IDs, malformed
cross-references and altered catalog/actor/archive/root binding. Scalar digests and
all requisites remain private, never structured logging or the non-PII journal.
Suggested bounds:256documents/1024images/256operations/8192direct links, plus the
absolute two-MiB payload bound. Capacity rejects before the next file dispatch.
Repository validates envelope/references; route/permission/transition decisions
belong to the save owner. Whole-revision conditional publication uses exact digest.

## Original workflow through an explicit simulator

1. Admission rechecks captured destination/source revisions, current actor/type/
   person/printed-form facts, signature constraints and accepted creation prompts.
   Stand directory facts are explicit fixtures; never substitute native facts reader.
2. Dispatch durably records operation intent and its actual allocated simulator
   identities before immutable file publication. New/version/replace/printed/copy
   preserve source target combinations; replace CAS uses the complete captured
   source and immutable file plus catalog pointer swap, not native in-place claims.
   Existing operation forbids another file dispatch even after lost response.
3. Publish exact sealed stage once. Reread catalog/CAS and original captured
   revisions before committing document/image/main pointer; original first-image
   main rule and requested printed/original storage remain explicit.
   A canonical file alone is not a saved document. Pending intent remains evidence.
4. Probe only exact catalog operation and actual IDs, current authorization and
   complete stage/content facts. Independently verify file bytes/hash and native
   reopen format/pages/length before ContentConfirmed. No lookup by name/date,
   suffix-only proof, caller-provided guessed IDs or automatic dispatch replay.
   Native inspection reuses SourcePreparationDecoder's bounded PDF/TIFF page
   traversal in a read-only API: no prepared copy, raster or rewrite. A separate
   framed probe worker holds exact canonical ledger/root/stand-marker/read-share
   leases across hash/native inspection. Its private scalar reply must match the
   captured stage and actual zero process exit; codec initialization stays out of
   filesystem-only commit commands. Parent owns finite process/queue deadlines.
5. Required persons then captured direct links then fax association each receive
   durable exact step evidence. Keep verified partial bits on failure; never call
   native finalization. Last group publication precedes completion. Recovery probes
   existing facts only; unknown/incomplete steps require an explicitly reviewed
   continuation, never reconstruction of a dispatchable user source request.
6. Unreferenced canonical deletion requires exact private ownership and catalog
   decision; unknown operations keep evidence. Old replacement content remains
   retained until an explicit retention/ownership decision. Stage cleanup is separate.
7. Simulator viewer/edit adapters recheck their catalog origin and ownership on
   every read. Stand-only optional follow-ups must remain separate from native
   work/mail/form integrations. GUI clearly selects simulator provenance.

## Implementation and acceptance order

Concrete owner slice: explicit initialization creates only an empty catalog and
returns its SimulatorDocumentContext. Configured stand directory fixtures (types,
persons, country confirmations, printed forms and storage IDs) are immutable
snapshots replaceable by the fixture controller; recheck before each publication.
No native directory access or synthetic fax authorization by integer coincidence.
Unregistered acquisition fax and replacement of a duplicate printed-form image
stay capability-gated until their assigned acquisition/deletion owners exist.
One active/sixteen waiting owner calls, five-minute deadline including queue wait;
publication uses whole private CAS, with an independent ten-second exact digest
observation after a lost write response. A reserved operation may return its actual
private allocated IDs on failure, but never content success or another dispatch.
File publication precedes a fresh full source/target/link and directory recheck;
new document/image/main pointers publish together. Required groups publish in
persons → bases → results → fax order, keeping earlier exact durable proof on
failure and explicit fault checkpoints. Current finalization/probe authority must
reject a changed rendition or any changed prior group; durable old completion
evidence alone does not authorize current pixels or reset a dirty native source.
Unknown publication retains all evidence; no automatic retry or file deletion.
Finalization also has a durable one-shot barrier before its first group; a restart
or second direct call cannot silently complete missing groups. Exact complete
operations may be observed without rewriting them. Read adapters expose only
same-catalog current snapshots. Existing B11 property-edit port is deliberately
read-only in this stand composition until its separate simulator mutation contract
is provided. The canonical source resolver remains Infrastructure-only; a B12
working-copy import must independently match its exact digest, followed by a fresh
full source/property/pointer recheck. Default native archive path naming is never
used to guess operation-named standalone content. Public viewer roots are only
trusted configuration; they cannot select arbitrary paths or native origins.
Original reduced file replacement carries no printed/storage/main changes. Its
recovery expectations must retain the captured source image's printed-form and
paper-storage IDs, rather than substituting insert defaults NULL/0. This restores
the existing client contract without extra SQL parameters or database writes.

First strict catalog mapping/repository/context, then actual admission/dispatch/
probe/finalization and stand source/view adapters, then programmatic legacy save
layout/MVVM composition. Whole B13 tests/finite GUI follow all logic and visual.
Compile/format/existing regressions are allowed during logic, no new B13 tests yet.
Fault/restart/CAS/capacity/lost responses, marked real UNC, exact reopen, all save
modes, source/target rights/signatures, partial groups, native-provenance quarantine
and 100MiB performance belong to whole-stage acceptance. No production parity is
inferred from this simulator or successful compilation.

Mapped catalog slice validation: focused format/verify passed; full Release0warnings/errors13.63s, existing architecture4PASS/0SKIP20ms and plan21areas/42scenarios passed. Final indexed document/image reference check also compiled after avoiding repeated full image scans. Subsequent owner logic now implements allocation/admission/one-shot dispatch/native reopen/finalization and read/source ports; compile verification is separate from runtime acceptance. New B13 functional tests remain deferred to the whole logic/visual phase. Viewer/desktop, acquisition/deletion capability slices and full acceptance remain next.
