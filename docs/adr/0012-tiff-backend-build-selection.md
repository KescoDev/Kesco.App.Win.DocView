# ADR 0012 — build-selected TIFF sessions inside the imaging worker

Status: implemented and locally correctness-checked, A-NATIVE-LIBTIFF-01 revision40; independent performance/production acceptance pending. Immutable product/package handoff: [final-handoff](../handoffs/native-libtiff-01/final-handoff.md).

`DocViewTiffBackend=Managed|Native` selects one internal session implementation. Managed remains the default. Eleven production consumers use the same bounded subset of directory/tag/strip/tile operations; pixel transforms, source admission, Wang serialization, manual lossless directory/raw-copy writing and application/worker behavioral contracts remain shared. This is not a public replacement libtiff API. Unknown tag setters and unsupported native ABI fail explicitly; Native never falls back to Managed.

Native links pinned C libtiff 4.7.2, zlib 1.3.1 and libjpeg-turbo 3.1.1 statically into a small x64 C shim. Calls into variadic TIFFGetField/SetField are confined to typed, allowlisted C functions. Per-handle errors and allocation limits are used. Managed streams retain Windows Unicode paths, sharing and bounds; rooted callbacks never allow managed exceptions across the C boundary. Native calls remain subject to the existing worker/job cancellation and process deadline. No TIFF native library is loaded in the UI process.

All managed project outputs/intermediates are isolated by backend/project/configuration/RID; native build directories additionally identify toolchain. Copy/publish resolves the actual selected worker output, not a guessed shared directory. Browser assets keep their sibling deployment names. Native failures are build/runtime errors, not successful managed packages.

Transformed lossless tiles use the selected encoder: the original .NET zlib implementation for Managed and typed libtiff tile encoding for Native. Raw compressed passthrough remains shared and is declared separately. BitMiracle remains a test oracle in Native tests, not a runtime codec dependency of the Native worker. Codec correctness, packet identity and two packages from the same source are mandatory before completion; performance claims depend on B's independent comparison.

The existing physical transformation limit of 128,000,000 pixels remains unchanged. A 192 MP source can be previewed or cropped within supported bounds; a full physical rewrite of that page is not admitted. BigTIFF remains unsupported. Native JPEG SIMD is disabled in this build; old JPEG is configured but lacks a representative correctness fixture.

Sources: [upstream release](https://libtiff.gitlab.io/libtiff/releases/v4.7.2.html), [typed tag requirements](https://libtiff.gitlab.io/libtiff/functions/TIFFGetField.html), [per-handle limits and handlers](https://libtiff.gitlab.io/libtiff/functions/TIFFOpenOptions.html). Source archive hashes and toolchain versions are pinned in the native dependency lock.
