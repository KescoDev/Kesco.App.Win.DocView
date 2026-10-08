# B-MERGE-R08 focused proof

Build `Proof/DocView.PreMerge.Proof.csproj` and
`Supervisor/DocView.PreMerge.Supervisor.csproj` in Release. The proof uses the
current WPF composition's `ImagingWorker` deployment. Pass a fresh private
`-ArtifactDirectory` and the exact A synthetic `-CorpusDirectory` to
`Test-PreMergeCorrections.ps1`. The mega/vector source digests are pinned in code;
sources are borrowed read-only, never regenerated, changed or committed.

The unchanged Guard438ee53 uses a Local session lease. Its independent retained
whole-tree supervisor encloses the proof's 1 GiB/16-process job; each production
decoder retains its original 512 MiB/one-process quota. The inner supervisor's
360-second deadline and outer 400/120-second scenario/step deadlines are finite.
The WPF proof compares actual native pixels and current page/revision identity,
opens two independent windows, then closes while a demand is active. OFF is the
primary configuration; explicitly ON is a separate regression, never a new default.
Strict private native page facts include MediaBox/CropBox/rotation, not just size.

`-Baseline` records the original viewport and PDF failures. Diagnostic `Success`
means the measurement and cleanup completed, not that those product cases passed;
inspect `FramePresent`/native `Success` in each evidence row. `-OriginalWorker`
runs only the PDF baseline against an explicitly pinned private old Release worker,
with current host/proof binaries; its distinct binary provenance must be recorded.
Failed trials and process-exit receipts are retained outside Git.

The startup read-only adapter ports are synthetic fixture authority; this proof
does not claim SQL/native production integration or external delivery acceptance.
