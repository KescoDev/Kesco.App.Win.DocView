# DocView.Imaging.Contracts

Database/UI-neutral bounded page DTOs and IPC allocation limits. Application,
Infrastructure and the isolated decoder share these contracts; this assembly
references only .NET. PageFrame transfers ownership of opaque BGRA bytes to its
caller. Maximum output: four million pixels, 4096 per edge; JSON header: 8192 bytes.
PageRequest is the worker's technical request, not Domain's archive-list page.
Validation and sizing are covered by ImagingTests and real-worker contract tests.
