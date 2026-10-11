# Revision45 — bounded TIFF-to-PDF capability decision

Before implementation, 2026-10-11. Coordinator task: A-OUTPUT-CORRECTIONS-45.

The exact R44 main/worker reproduces the document119 refusal. Read-only directory evidence identifies descriptive ASCII tag270 on119/37314 and page sizes above the existing12MP allocation gate on122/37315. The latter is not a held-source-copy failure. Typed worker reasons will distinguish these admission failures from other stages.

Decision: introduce a sequential PDF writer for admitted TIFF pages without retained layers. It embeds lossless RGB samples in bounded vertical bands, closes each TIFF decoder before moving to the next page, writes compressed streams directly to the private destination, and independently reopens each page/band. It retains descriptive TIFF tag bytes in named per-page PDF streams; no colour profile, orientation or Wang data is silently discarded. Existing layer authoring remains on the current bounded PDFium path; a retained layer outside its capabilities remains an explicit refusal. Source files, rights, archive publication and physical DPI are unchanged.

The image representation may contain several image objects per page. Their ordered, contiguous bands reconstruct the original cropped sample grid exactly. Page boxes use source DPI, flips are explicit matrices, and rotation remains a page rotation. Preview render hashes at different DPI are not an embedded-sample oracle. Checks will cover source hashes, independent sample/geometry readback, page order, crop/flip/rotation, description retention, explicit colour intent, unchanged layer paths and partial cleanup/cancellation. This is a coordinator DIV proposal for extending DIV-109, not a claim of separate user approval.
