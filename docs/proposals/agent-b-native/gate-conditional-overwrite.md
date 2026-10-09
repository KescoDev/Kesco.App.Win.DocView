# Exact remaining contract gate — in-place native overwrite

Affected capabilities: BGA-005 ordinary replace / previous printed rendition and BGA-007 replacement of the source remainder after first selected-pages commit.

Accepted requirement: docs/adr/0007-document-save-protocol.md, "Probe и восстановление без изменения схемы", lines 82–93. The baseline must stay protected through metadata COMMIT and physical file replacement, including legacy writers. A local editor reservation, session mutex, last-second read or simulator CAS does not supply that guarantee. Unsupported is required before dispatch until this contract is established.

Source evidence: pinned legacy cda8bc4eb27e7c72189ed40781b1d10cbebf1537 and original dbo.sp_ИзображенияДокументов_InsUpd / file-update flow. Existing image identity is an Int input/output argument; there is no expected-revision/digest argument. The metadata transaction commits before the following external file phase. The locally read InsUpd definition SHA256 is C2796888685413DB67E91CADDD1748DB1CBDDE6D843FA927C05368DA7DFF3CA0. Its availability does not prove conditional overwrite.

The original printed-previous flow also changes multiple related image rows/files; a current inventory and optional deletion cannot replace a protected operation-bound result/recovery contract. Source observations and native request matrix are recorded in the feature source matrix. New rendition remains a distinct explicitly chosen Copy operation, not a silent replacement of Replace.

Decision: keep the specific native capability refusal before any write. Retain the first Save receipt and source/draft/remainder ownership. Native missing-group continuation is separate and implemented; it does not authorize source overwrite. No fallback to stand replacement, new procedure, schema/column write, outer transaction, server option or master reinstall was introduced.

To close: establish and review an existing original server/file protocol that protects the baseline across the entire overwrite interval and produces authoritative partial/recovery evidence, or explicitly revise this accepted capability contract in a separate coordinator assignment. Merely running the current procedure successfully under an administrator is insufficient. This packet neither invents a server CAS nor silently weakens the accepted contract.
