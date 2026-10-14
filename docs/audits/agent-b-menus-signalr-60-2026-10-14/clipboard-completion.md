# Clipboard follow-up: independent B item closed

14 October 2026. Product and helper pin: `67ff6649` on `codex/agent-b-60-2026-10-14`. This finding supersedes the earlier claim that DocViewCopy was a functioning serialized cross-client format awaiting migration. It does not close the separate A host or production-server acceptance gates.

## Legacy evidence

The supplied legacy checkout targets .NET Framework 4.7.2. DocGrid.cs creates `object[] { int[] ids, Context context }` for `DocViewCopy` (name copying around line 358, code/link copying around lines 1193/1201). Context.cs has neither Serializable nor an ISerializable implementation. A repository-wide C# search finds the only GetData/GetDataPresent consumer in the commented-out paste handler around lines 244–246. No active consumer was found in the supplied sources; this is not a claim about unavailable third-party applications or other versions.

The focused Framework fixture compiles the original Context.cs and ContextMode.cs unchanged; the unused Employee field is null and its type is stubbed. The fixture is not a full legacy application launch. Actual observations, asserted with a failing exit code on any deviation:

- Same DataObject: the original object-array reference is readable.
- Binary serialization: SerializationException.
- Persisted Windows clipboard: SetDataObject returns and advertises DocViewCopy.
- Independent Framework reader: DocViewCopy is null; Unicode text remains `11507,11562`.

Thus there is no usable serialized object contract to reproduce from these supplied sources. The migration does not advertise an unusable object payload or enable BinaryFormatter. Earlier reports described this as missing binary compatibility without checking whether the original contract worked; that conclusion is corrected here.

## Actual interoperability defect fixed

The new cross-process test initially failed for a real reason: Framework WinForms decoded CF_HTML using ANSI, corrupting a Cyrillic link caption written by WPF as UTF-8. DocumentClipboard60 now HTML-escapes markup and emits non-ASCII characters as numeric entities. The HTML payload is ASCII while rendering retains the original Unicode (including supplementary characters); byte offsets remain correct. Both archive and linked-document copying use this common formatter. Unicode plain text and captured selection order remain unchanged.

## Validation

- Native WPF/helper build PASS; one existing ManagementFilters CS9124 warning.
- Two DocumentClipboard60Tests PASS: offsets/escaping/Unicode round-trip and captured IDs/invalid identities.
- Actual WPF synthetic-main probe: **47 checks PASS in each of Legacy, Light and Dark**. Independent Framework processes read single code, document name, multiple codes and HTTP/HTML copying; exact Unicode text and HTML are compared, including Cyrillic captions. Own processes exit under bounded supervisors.
- The first HTML interop failure is retained in `artifacts/docview-copy-60/menu-Legacy`; corrected runs are `artifacts/docview-copy-60/fixed-{Legacy,Light,Dark}`. Framework source hashes and observations: `artifacts/docview-copy-60/verified2`. TRX: `artifacts/docview-copy-60/tests/clipboard.trx`.
- Reproduction commands and isolation boundary: `tools/validation/docview-copy-60/README.md`.

No SQL, external mail, shared host edits, protected-file access, product merge or new distribution. The independent clipboard item is closed; existing A exact-handoff/application and live-server gates remain as recorded in completion-checkpoint.md.
