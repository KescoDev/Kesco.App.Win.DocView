# B2/B3/B4 checkpoint — native copy, image deletion and missing groups

Not a complete B-NATIVE-FORMS-07 handoff. B1 is separately recorded in b1-checkpoint.md.

Native CopyImage now uses the full original new-rendition RPC matrix (existing document ID, NULL image IO), fresh source/catalog/target baselines and a borrowed editor output recipe. NativeDocumentSaveDesktop.ShowCopyAsync captures the source graph without clearing/checkpointing it. Shared editor/menu binding remains an additive handoff to A.

Native image deletion calls only sp_Delete_ИзображениеДокумента with its original Int identity. The original procedure owns history, main pointer and audit; files are not removed. Fresh full facts/history preflight and the actual editing-owner reservation protect current local drafts. A durable dispatch fence is written in the existing private journal. Only normal RPC response plus independently validated whole-facts receipt can be confirmed; lost response/invalid postcondition/receipt-storage failure remain Unknown across restart without replay. Proposal DIV202 records original non-CAS semantics; DIV203 records copy-as-new-rendition.

New native Save operations retain bounded current-user DPAPI-protected original completion metadata in the same journal. Explicit missing-group continuation reauthorizes document/link/fax captures, fences each attempt, preserves confirmed groups and never calls content dispatch, preparation or optional followups again. Uncertain groups retain an open fence. Historical journal records without original capture stay gated.

Validation: WPF build passed with zero errors/warnings. 66 targeted tests passed, zero failures/skips, including actual private worker journal reopen, encrypted capture, duplicate/lost-response deletion, same/different-document copy RPC descriptors, stale/revoked source and continuation guards. SQL responses were controlled ports, not live database mutation. Two pre-existing CA1416 test-compile warnings remain in A-owned LegacyDatabaseConfigurationTests. Earlier two anonymization expectations now explicitly select DisableAnonymization=false, matching their intended scenario while preserving the project default readable logging.

Replace/printed previous rendition/native remainder, whole-document/form delete/merge and image-less form print continue below this checkpoint; no capability is claimed complete from a build alone. No schema/DDL/grants/master installation, shared lease or moving ref merge. experiments and protected user blob preserved.
