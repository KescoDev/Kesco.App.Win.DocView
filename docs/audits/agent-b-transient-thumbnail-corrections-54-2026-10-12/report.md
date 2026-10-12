# B54 — R54-01 bounded transient thumbnail admission

Result: IMPLEMENTED_AND_TESTED_SCOPED; coordinator review requested. Branch `codex/agent-b-found-tiff-2026-10-12`. Product commit `4495b35bd32f8491a45be72e9d513ad9895da2a7`, tree `18f29153a2e1c7bdff91aa2971677fab280a1df5`. Coordinator documentation update `86771ea51e1fcbf1f80c58bb025a91739295c333` synchronized in own branch at `d1b08a58eb76c120a8419a4adc3b6d89427ffd29`, tree `661e314b669a7971368a0e483019a0669dabd20c`; no src/tests difference from tested product. No A product or integration merge performed.

## Reproduction and result

Real DocumentEditorViewModel / editing session fixture, synthetic four-page graph; controlled BeforeRender failures and monotonic thumbnail clock advanced12s per attempt. The real30s read supervisor is unchanged; no actual12s sleeps or codec failure claim. Each request has5s test supervision; serialized test supervisor15s. Before replay uses the two owned Core files from coordinator base `7237e1e94e16b2a23014eb1647d172868cc70b2d` plus the new working-tree regression; saved final source bytes were restored in finally. This was a controlled before-source replay, not an independently committed product build.

Before: one unchanged demand repeatedly attempted A/B: total10, A5, B4, C1; healthyFrame=False. After eight calls a test-only NotSupportedException circuit breaker terminates each remaining artifact. C's eventual attempt also hits that breaker, so this does not demonstrate natural settling of the old pump. The real fixture regression fails, bounded, rather than hanging. Evidence: `C:\docView_migration\artifacts\AgentB-B54\before-counters.txt` and `b54-before-counters.trx`.

After: A/B each fail once; C succeeds once; total3; IsLoadingThumbnails=false and completion settled. Advancing clock60s alone adds zero calls. Next explicit demand retries only A/B once each, total5; healthy C retains the same frame. A second case with three slow failing pages and healthy tail D completes with4 calls, next demand adds3 (total7). No production cooldown increase or permanent transient ban.

Additional regressions:

- A still cooling at admission cannot become eligible merely because B consumes12s; A/B/C cumulative3, next genuine demand adds A/B once.
- Output graph revision, annotation filter notifications and identical viewport echo retain the existing pass: thumbnail executions stay3. Changed viewport width admits two failed pages, total5; explicit Refresh reloads all three once, total8.
- Expanded overlapping demand retains the uncancelled active read; A/B/C each execute once, healthy tail succeeds.
- Caller-cancelled pending read is excluded from retained attempt accounting; fresh demand performs its own successful read (two render calls overall).
- Existing terminal refusal/refresh, artifact integrity, physical changes, excluded-page restore, overlap, cancellation and editing session tests remain green.

## Admission contract and bounds

Public SetThumbnailViewportAsync is an explicit external demand. The production EditorViewportLoadCoordinator creates external intent only when requested dimensions, ordered realized page IDs or detail viewport change, or Refresh is requested. An identical layout echo is not new intent. Internal PropertyChanged/Apply/reconciliation updates rows and physical identity through a separate internal entry point; graph/output/annotation revisions alone cannot clear attempt state. The coordinator records admitted external intent before callbacks, preventing its own notifications from inventing another retry pass.

Each pass holds at most one attempted physical identity per current realized page, capped by existing128-page viewport validation. Attempt state is pruned when pages leave the viewport or physical identity changes, and cleared on demand/authority teardown. Physical identity uses the existing BasePageEquals policy, excluding output/annotation/global revisions. Inclusion changes invalidate old entries, preserving excluded-page restoration. New external demand resets the pass and accounts for a retained, current, uncancelled read; an already cancelled read cannot consume the fresh attempt. Eligibility is sampled at admission: a page still in cooldown is marked unavailable for that pass. Expiry during another read never creates a new attempt. Existing B53 terminal page/artifact failure admission and refresh rules remain authoritative.

## Validation and scope

At product4495b35b: targeted editor/session/rendition/thumbnail filter passed **85/85 Managed** and **85/85 Native**, zero failures/skips. Six new tests exercise the actual editor/session fixture and production coordinator. Test projects report existing analyzer/platform warnings. Managed WPF Release build passed with zero warnings/errors. Both configurations use `DocViewTiffBackend` and `DocViewSkipPublishedWorkers=true`; no full suite, GUI48, corpus or soak repeated. Test evidence: `tests-managed.txt`, `tests-native.txt`, `b54-managed.trx`, `b54-native.trx`, `build-wpf.txt` under the evidence directory above.

Only DocumentEditorViewModel.Thumbnails.cs, EditorViewportLoadCoordinator.cs and new DocumentEditorViewModelTests.TransientAdmission.cs changed in product. No adapter/worker protocol/codec/SQL changes. Central SQL120 policy, DatabaseActivity and DatabaseWaitCursor are unchanged; protected host was not read, hashed or edited. Experiments/untracked preserved. Own test/build commands finished successfully; no surviving testhost/DocView/ImagingWorker process with executable under this checkout was found. No shared guard occupied, no foreign processes terminated.

Remaining: coordinator source review/merge and actual48-page combined scenario after merge. Original unavailable TIFF incidents remain REAL_NOT_VERIFIED; no production/domain acceptance claimed. A54 SQL receipt work belongs to A and was not implemented here; fax/close122 remain paused. Stop for review after ordinary push.
