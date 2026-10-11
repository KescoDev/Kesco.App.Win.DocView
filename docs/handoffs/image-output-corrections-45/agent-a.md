# A-OUTPUT-CORRECTIONS-45 — implementation and worker handoff

Product `5639573d58c335d961a878338d76926d4627101d`, tree `e71d30ec2ead4b457ca1a5ffa3dcb9a0b1cf67f3`, own branch `codex/agent-a-native-libtiff-2026-10-10`. R44 fixes and current UI are inherited. No integration merge. Status: **IMPLEMENTED_AND_WORKER_VERIFIED; INDEPENDENT_GUI_ACCEPTANCE_OPEN**.

The new layer-free TIFF→PDF path writes lossless bands directly to the private output and verifies every embedded band after reopening. It removes the whole-document bitmap requirement without raising the old raster quotas, decoder cache or1GiB output limit. Original samples, DPI/physical boxes, page order and explicit transforms survive. Descriptive ASCII tags are retained as raw per-page streams; significant unknown metadata/profiles are still refused. Retained/modified layers and mixed formats retain the existing authoring path and its capability bounds. [DIV decision](capability-decision.md), [stored-data contract](output-contract.md), [performance causality](performance-causality.md).

## Reproduction and causes

Old immutable R44 worker `6f7dde07` was actually invoked against all six existing sources.119/37314/37315/122 refused,123/121 succeeded with exact embedded samples. Sources remained unchanged and private working files were removed. B's R44 main-GUI failures remain the main-route reproduction. A's own CoreGui attempt stopped at main-panel-width-resize-restore; the OutputMenus attempt reached editor119 and menu/chooser checks but timed out during print-chooser checks before actual output-content actions. Those are failed/incomplete attempts, not an independent successful reproduction of the complete export route.

| Document | Selected-page cause in R44 | Additional All-page constraint | Correction |
|---|---|---|---|
|119,200 pages|TIFF tag270 is absent from the former PDF PixelTags whitelist|Aggregate24MP raster budget precedes metadata admission|Preserve descriptive bytes; sequential bands|
|37314,1000 pages|Same tag270 admission|Aggregate24MP budget|Same bounded path|
|37315,8 pages|12000×16000=192MP exceeds12MP/page|Whole-document raster allocation also unsuitable|Bounded row/block processing; natural gray storage|
|122,2 pages|4096×6144=25,165,824 pixels exceeds12MP/page|Aggregate budget also too small|Bounded RGB bands|
|123,2 pages|No stored-data failure:2400×3200 at300DPI|200DPI preview is a different rasterization|Exact normalized samples and576×768pt boxes retained|
|121,2 pages|No stored-data failure:384×288 tiled RGB at300DPI|Preview hash is not encoded-image proof|Exact samples and92.16×69.12pt boxes retained|

`SourceAcquire` is the outer workflow stage, not evidence of a broken held-source copy. Native output admission is now distinguished by the closed `NativeOutputRefusal` value, existing RequestId/OperationId and `Operation=Editing.PrepareNativeOutput`. A real worker/profile refusal test verifies those fields even with anonymization enabled and rejects source-path disclosure. No transport copy redesign was needed.

Capability reasons: `RasterPageBudget`/`RasterDocumentBudget` identify the retained whole-bitmap path; `TiffMetadata` identifies the PDF tag/profile admission; `PhysicalGeometry` covers missing/unsupported density/geometry; `TiffSamples` covers lossless sample/block-band admission; `OutputCapacity` covers byte/object capacity. `Unspecified` remains for pre-existing guards without a narrower classification. `RetainedLayers` is a reserved enum value; this change does not claim all older layer refusals now emit it. Typed values are accepted only on Unsupported error replies, not Ready or undefined enum values. User-facing explanations retain the original and draft.

## Checks

Four final candidate invocations completed normally: Managed All19/19, Native Selected19/19, Managed Selected20/20, Native All20/20; zero skipped/failed. The later20-test sets add actual-worker correlation/privacy and include the final band-matrix check and marked-output test. These are focused tests, not the full suite. Per-document facts and worker hashes are retained; do not relabel all earlier candidate binaries as the final published executable.

Each backend exported Selected and All for119/37314/37315/122/123/121. The independent test uses LibTiff.Net and PdfPig, verifies every selected sample, band placement, physical size, page count/order and absence of unexpected annotations, then checks source SHA256 and zero private working files. Native product decoding remains the native backend; its reference reader is independently managed. Wrong-page substitution is rejected. Separate real-worker tests cover description retention, crop/orientation/flip/rotation, release marks, authored layers, vector/text PDF preservation, PNG/JPG/BMP related paths and cancel/close after a partial PDF actually appears. Every successful supervisor confirms whole owned process-tree termination and mutex release.

The final published binaries separately passed all six Selected exports on both backends. A test-only follow-up `e2dba2969f67549f0333daf2ceb3c6754784a3bc` then exercised those same immutable workers: a retained Wang note survives TIFF→PDF and is found by PdfPig; an independently verified opaque Wang tag refuses Keep, while explicit Remove produces exact source pixels with no annotations. Both1/1 passed. The first negative fixture omitted custom TIFF-field registration and therefore wrote no opaque tag; its two failed attempts are retained. The corrected test asserts the write and independent raw tag read before exercising output. No product or package changed for this fixture correction.

One full-output observation per backend, seconds; includes worker source verification, decoding/compression, writes and closed-output verification. This is not pure codec CPU, a repeated mean or a backend comparison under controlled load:

|Document/pages|Managed preparation|Native preparation|Managed independent readback|Native independent readback|PDF MiB|
|---|---:|---:|---:|---:|---:|
|119/200|23.11|26.89|7.75|7.80|120.71|
|37314/1000|119.88|137.45|76.01|67.30|603.65|
|37315/8×192MP|87.33|98.52|25.73|26.82|478.13|
|122/2|2.41|2.42|0.83|0.68|0.21|

Changed files→checks: streaming writer/PdfTiffSource/PdfDocumentOutputWriter→existing-corpus Selected/All, raw independent readback and transform/layer/mixed-format tests; protocol/exception/worker/transport/provider/diagnostic allowlist→typed worker refusal and privacy/correlation test; all paths→partial-output cancellation and provider-close cleanup. No SQL or archive writes were exercised by the import-based worker checks.

## Published pair and evidence

The pair uses one clean source/tree, single-file DocView.exe/worker/browser apphosts and private shared .NET10.0.12. Distribution is self-contained; individual apphosts are framework-dependent on that private runtime. DeploymentProbe is absent. Exact directories, ZIP/manifest/worker hashes and inventory checks are in [report.json](report.json). Both published executables answer the runtime identity protocol: Managed2.4.660.0 and native libtiff4.7.2/ABI1. Old R44 packages/evidence are unchanged.

- Managed: `C:\docView_migration\publish\DocView-Revision45-Managed-5639573d-20261011-202752` (811 manifest files verified).
- Native: `C:\docView_migration\publish\DocView-Revision45-Native-5639573d-20261011-203050` (812 manifest files verified).

ZIPs and hash sidecars are adjacent. The manifest excludes itself; the TIFF inventory additionally seals the package manifest. The original publish receipt's SmokeTested=false is intentionally not rewritten: later worker/runtime verification belongs to this handoff, not a retroactive mutable package receipt.

Private evidence root: `C:\docView_migration\artifacts\DocView-A-Output45-612167db9f754d5891ec6e89cd92ca24`. `focused-checks.json` summarizes the four candidate runs; each corresponding directory retains per-page output-contract.json, PDFs and supervisor/TRX evidence. Separate `published-*-selected` receipts exercise the newly published worker binaries, and `published-*-identity` receipts prove runtime identity and owned cleanup. Package manifests remain beside/in their immutable distributions. Source files were only read.

Earlier failures are retained: wrong independent-test workspace, identical-page negative-control fixture, the independent reader's whole-file memory load (testhost reached3.3GiB; owned testhost stopped), RGB-only full outputs reaching the existing1GiB limit, and a memory sampler's sharing conflict on the supervisor identity file. The reader now streams files; gray sources remain gray instead of tripling RGB storage; final supervisors run without that sampler. These failures are not successful timings. Sampled worker memory is interval evidence only, not a measured whole-lifetime peak claim.

## Remaining gates

1. B must accept this exact pair in the real main GUI: local PDF Selected/All for the required sources, then affected long-order gestures and Full3×backend. A's actual worker result does not close this. B's `f4e2b9c0` adds a band-aware independent oracle after reading the contract; it is not yet acceptance of this pair.
2. Broad displayed-WPF/overlay/Wang and atomic-output acceptance remain explicitly open wherever independent evidence is absent. Description byte retention has an A regression; B notes its separate raw-metadata reference gap. Large retained-layer/mixed-format conversion, unknown profiles and unsupported sample representations remain capability gates, with no automatic dropping or rasterizing of layers.
3. The earlier A OutputMenus timeout has `MISSING_ORIGINAL_RECEIPT` in the external cleanup postmortem despite a separate owned-process receipt; no whole-tree PASS is claimed for that attempt. Successful final worker/build/publication invocations have their own explicit cleanup proofs. Source/profile/capacity refusals preserve the original/draft.
4. Coordinator review/merge and exact post-merge validation are pending. Console filters remain QUEUED_AFTER_MERGE; cacheOFF/schemaOFF/server-visible SQL patterns and fax pause are unchanged. Protected files and unrelated untracked work were not touched.
