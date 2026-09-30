# DocView.Domain

Business concepts for the first read workflow: employee/folder identities,
navigation hierarchy, list rows, metadata cards and bounded page requests.
WorkspaceRules validates ownership, parents and cycles without reordering or
silently hiding folders. No project/package dependencies; Application uses these
models. UI, drivers and integration APIs remain outside this layer.

Rule and boundary tests live in tests/DocView.Tests/ArchiveTests.cs. These models
do not yet define document editing, lifecycle transitions or image ownership.

FolderName preserves legacy rename normalization and its 50-character limit.
ArchiveEmployee.CanManageFolders is a presentation capability, not an authorization
grant; the write provider rechecks the authenticated owner. FolderRenameTests cover these rules.
