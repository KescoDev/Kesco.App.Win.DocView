# Revision45 — bounded export and Signature.Read observations

This is a causal follow-up of the existing corpus, not a new codec benchmark. The worker test's import, preparation, evidence copy and independent readback are separately timed in the final receipts. Preparation includes source seal/hash, TIFF decoding, lossless row conversion/compression, file writes and closed-output verification. It is not pure libtiff CPU. Local imports intentionally have no SQL/SMB and do not establish domain latency. A's failed GUI setup/timeout attempts and interrupted test-tool attempts are retained as failures.

The former writer allocated a whole native bitmap, copied it into a PDF image, and retained imported images in the output document. Its12MP/page and24MP/document gates were conservative implementation memory limits, not TIFF/PDF format limits. The new layer-free TIFF path retains a row, bounded TIFF block cache and small band proofs/object offsets. It writes Flate directly to the private file, uses lossless horizontal prediction and preserves natural grayscale instead of tripling it to RGB. PDFium verification processes at most1MP of decoded image samples at once and closes its document per page. Original file/decoder bounds,1GiB prepared artifact limit and finite worker supervision remain.

Initial RGB-only all-page attempts reached the existing1GiB output limit for1000-page/mega TIFF; they were not accepted. Grayscale storage is a representation correction, not a raised byte quota. Independent test-tool whole-file loading was also removed in favour of seekable FileStream/PdfPig and streaming SHA256. One interrupted whole-file-reader attempt reached3.3GiB in testhost; this was not worker memory. Sampled worker counters are interval evidence, not a complete lifetime/series peak claim. A memory sampler reading the supervisor identity file caused a sharing violation in a later attempt; that attempt was terminated with own-tree proof and is not accepted. Final runs use the unchanged supervisor without that sampler.

## Why Signature.Read repeats

Source call chain for an ordinary visible page, even with no DB stamps:

1. `DocumentStampPageComposer.ComposeAsync` reads the page/content facts and a signature baseline (one Signature.Read).
2. `DocumentStampOverlayService.ReadPageCoreAsync` brackets the stamp-row/rotation read with before/after signature reviews (two).
3. `DocumentStampOverlayService.ComposeAsync` calls that page review before and after composition (four more). The no-stamp branch returns the base frame between those reviews.

Thus this chain alone can produce seven signature reviews per composed page/frame. Thumbnail and full-page requests each have their own current-content intent. Signature windows, catalog/placement/commit and history revalidation have additional explicit call sites. The service gives each read a new OperationId; the SQL operation is correlated to its parent scope. These are server-visible authority/revision checks, not codec operations. No required reads were removed and no cache was introduced.

B's exact R44 failed FullManagedFinal `observed-calls.csv` contains5610 distinct Signature.Read SQL.Client OperationIds and5610 DatabaseOpen records. These are two recorded phases, not11220 distinct SQL reads. One concrete SQL.Client operation is8613a3bc-7c81-42e8-82ad-5eddc0907235, parentbf3df4b0-0970-4a69-ba05-42317cf09402,2119.1991ms. The private evidence includes the source CSV hash and six such pairs. These are client wall intervals; execution/network/server queuing are not separately proven. Do not add them to enclosing Content.Page or worker intervals or interpret their difference as WPF CPU. The failed718s Full attempt and its intentional gesture holds, runner waits and cleanup remain distinct from successful-route means.

No reproduced sync-over-async or redundant reload fix is included in this correction. Broader SQL/UI profiling, displayed-WPF fidelity, long gesture ordering and Full3×backend remain B/coordinator acceptance gates with their own pins and dropped-event coverage.
