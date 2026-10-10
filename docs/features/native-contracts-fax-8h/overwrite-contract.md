# Native overwrite: complete legacy SQL/file protocol

Status: **DECISION_REQUIRED**. Keep ADR0007 capability refusal before writes. This investigation establishes the actual delete/copy window; it does not authorize a weaker production contract.

Accepted product `bd56399b5ae19471bdf5305dbc56835c324471af`, tree `1330ba39e53aeb03f045665851c1f13ae5ec00ed`. Legacy `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`. Local definitions were read on localhost only, without executing procedures. Exact identities/hashes are in [inventory](../../audits/agent-b-native-contracts-fax-2026-10-10/source/inventory.json). Source files are CP1251; exported SQL definitions are UTF8.

## New evidence beyond B-NATIVE-FORMS-07

The earlier packet identified the metadata commit and absent expected-revision parameter. This packet follows the **registered COM implementation** through actual filesystem primitives:

* Original `legacy_addons/master/KescoDocs.wsc`, SHA256 `385AC34AB44C379A049AA4E58F4C7AC2BC72ECBDC96B02BFFEC956B271D49E42`, lines 69–166, implements `CreateDocImage`. `master.sp_CreateDocImage` calls this ProgID, not a hidden Kesco_XP overwrite function.
* Actual machine registration is HKLM Classes KescoDocs → CLSID `{1716F4E2-5BD2-4A97-941D-B3783C14CE25}` → `file:///C:/SCRIPTS/KescoDocs.wsc`. That installed file has SHA256 `236FCBB39E9D7E0C594E2715CB34E1180B54DDB7D6665991CA18C7C02AA6B902`; its stand-specific WMI connector/impersonation differs from original. Its **Copy→already-exists(10)→Delete→Copy** file sequence is the same. Original remote Kerberos delegation and installed stand impersonation are separate acceptance contexts.
* Original and installed WSC enumerate `CIM_DataFile`, invoke `.Copy(final)`, and, on existing destination, `.Delete()` the old final then `.Copy(final)` again. They do not acquire a baseline file hold, compare an expected digest, use an atomic rename/ReplaceFile, retain a backup, or wrap this in the SQL transaction. The WMI provider decides actual file sharing errors; this source specifies no CreateFile share mode that spans the operation.
* On Copy success the implementation rereads final size/time, deletes Temp source, and returns `OK<size> <LastModified>`. The Temp delete return is ignored. Concurrent final replacement can happen before this reread; size/time are observations, not operation-bound content proof.
* Kesco_XP source **is available**: x64 `proc.cpp` SHA256 `028AC57160DFEEC25D0685D5541E72FCDE781C90DCFC60511593CBCDD2205DF1`, plus `.def` and x86 equivalent. It implements UDP/IP helpers, not conditional filesystem overwrite. Available x64 DLL SHA256 `5E658A3B4CC0D661EEAA4731C242D99B0A507A12C69D205E34FCC3989C536EF2`, version 1.0.1. DLL presence does not make UDP a durable completion receipt.
* Installed master Create definition SHA256 `FF93A373B0A7A648493D4A2A61E481FD30D085EEAB67D4659D938BB1561808D8` validates/parses the WSC string, then destroys the COM object. Destruction failure can report an error **after the final file and Temp deletion already happened**.

The existing guard is therefore supported by additional concrete source evidence, rather than only absence of a parameter. No missing native source is needed to establish this particular delete/copy gap. The actual WMI provider's OS-level implementation/share behavior and a real domain deployment remain unverified; neither would supply an operation-level baseline contract absent in its caller.

## Full phase chain and authority

```mermaid
sequenceDiagram
    participant C as Legacy client
    participant S as InsUpd SQL
    participant M as master Create / KescoDocs WSC
    participant F as Temp and final files
    C->>F: Create unique Temp rendition
    C->>S: Exact doc/image/archive/temp/type/pages
    S->>S: Visibility/signatures/local archive/SID checks
    S->>S: BEGIN TRAN; metadata / rotations
    S->>S: COMMIT
    S->>M: CreateDocImage(server,path,temp,image,type)
    M->>F: Copy Temp to final
    alt Final exists
        M->>F: Delete old final
        M->>F: Copy Temp to final again
    end
    M->>F: Read final size/time; delete Temp
    M-->>S: Parsed size/time; COM teardown
    S->>S: Update pages/size/time/main; replication; UDP
    S-->>C: Original status / output IDs
```

InsUpd definition SHA256 `C2796888685413DB67E91CADDD1748DB1CBDDE6D843FA927C05368DA7DFF3CA0` is unchanged from the prior packet. Its lines 38–142 check actual visible image/document, image type, signatures, local archive/GetIP, printed form compatibility and authenticated SID. These are admission checks. They do not capture or protect the client's earlier editing baseline.

| Phase/source | Captured identities and lock lifetime | Failure/compensation | Observation and concurrent-writer window |
| --- | --- | --- | --- |
| Client `DocControlImageEditor.cs:496–530`, `DocImageDALC.cs:405–524` | Existing doc/image; archive ID; unique Temp basename; actual type/pages; original main flag; SID server-side | Temp export/move fails before RPC; client reports refusal | Temp is owned; original final is not held across RPC. Two clients can stage different Temp files for the same final image |
| InsUpd preflight / metadata, lines 38–215 | Int IDs; current signature/access/local-archive checks; normal SQL metadata transaction from line 146 to 215 | SQL rollback before commit; `sp_IsWorkingTest` before commit | SQL locks end at COMMIT. No expected revision accompanies the following master call. Virtual rotation rows may already be deleted |
| master/WSC admission | Server + archive local path + Temp basename + padded image filename + type | WMI/COM directory/source errors; source Temp may remain | Deterministic final path: padded 8-digit image ID in prefix directory. No writer-specific final path/conditional receipt |
| WSC physical replace | `.Copy`, then existing-file `.Delete`, then `.Copy`; no baseline lock spanning them | Delete refusal retains existing final; second Copy failure **after Delete** can leave final absent. No old-content restore | Independent legacy writer can intervene after SQL commit, after old-final delete, or before size/time reread. A reader may encounter sharing failure or temporary absence |
| WSC successful copy and master return | Reread final WMI size/time; source Temp delete; COM destroy | Temp delete errors ignored; COM destroy error after physical success possible | Reread can observe another writer's bytes. No operation/digest correlation. Loss of SQL response is not evidence of no effects |
| InsUpd lines 217–265 | Updates actual pages/size/change time, new-image saved time, main image; replication delete/insert; registration reliability and UDP | Separate post-file statements can fail; no outer transaction protects them together. Failed new-image/new-doc branch removes new metadata IDs; it does not restore an overwritten old file | SQL receipt is scoped original status/output IDs. UDP is a notification, not commit proof. New revision time is an observed file time, not CAS |
| Client receipt / later actions | Original status/output IDs; printed-previous deletion or selected-page remainder are **additional** operations | Error/reply loss leaves partial states; no authoritative original-intent recovery endpoint | Refresh/current file existence does not prove which action produced it. Never infer completed overwrite from later identical size/time |

## Three separate operations

| Operation | Original caller / file inventory | Additional effects and recovery implications |
| --- | --- | --- |
| Ordinary replacement | `DocControlImageEditor` exports the edited existing image to unique Temp, calls `DocImageInsert` with the existing image/doc IDs, preserves explicit main selection | One existing final is deleted/copied. Rotation metadata, file size/time, replication and UDP may disagree after partial failure. Other existing archive copies need subsequent replication. No new image is a substitute for this operation |
| Printed previous-rendition replacement | `AddDBDocDialog.SaveAfterAdd:1077–1115` moves a local file to archive Temp, verifies nonempty actual page count, calls **DocImageFileUpdate** for `addImageID`, then calls original **Delete(imageID)** if the update returned true | Target overwrite and old-rendition deletion are distinct; delete result is not used to change the already returned success. `DocImageFileUpdate` explicitly sends main=false. Separately, InsUpd **new-image + printed-form** path deletes existing matching printed renditions inside metadata transaction before creating the new image. These paths must not be collapsed into ordinary Replace. SQL rollback cannot restore a previously physically deleted file |
| Source remainder after selected-page Save | `DocControl.cs:2075–2140` captures `imageIDAfterSave`, `documentIDAfterSave`, main flag and original source. Once selected pages have been saved, a user choice exports remaining pages to another unique Temp and invokes original `DocImageInsert` with the source's existing ID; an unarchived source uses its original local file instead | First destination Save is already committed and cannot be undone by remainder failure. Second call can remove/replace source bytes independently. Declining remainder writes must retain first receipt and original source/draft. Neither selected destination receipt nor source absence is second-operation proof |

Printed-form cursor deletes (`InsUpd:166–176`) and client-side previous deletion are traced separately. No current read of a matching printed form can replace a protected inventory/receipt for the entire multi-image action.

## Decision options

| Option | Compatibility / loss risk | Changes and operation requirements | Available capabilities |
| --- | --- | --- | --- |
| **A. Keep refusal (recommended now)** | Preserves accepted ADR guarantee; users cannot overwrite these native targets. Existing new-document/new-rendition Save remains independently available | No DDL, grants, options, server or client shared lock. Retain original draft/source and first selected Save receipt | Explicit new rendition; recovery of already supported Save phases; guarded ordinary/previous/remainder replacement |
| B. Explicitly approve legacy-equivalent overwrite | Original last-writer semantics and sharing failures; possible lost update, temporary file absence, partial printed inventory, response-loss ambiguity. Parity cannot be called protected overwrite | Requires user/coordinator ADR revision and independent acceptance of each of the three flows. Source-backed narrow adapter, captured warning/receipt inventory and unknown/no-auto-repeat behavior; no new DDL. Real legacy writer/ACL/domain tests still required | Can enable original RPC semantics after review, but cannot promise preservation of a concurrent editor baseline or reliable replay |
| C. Separate server/file protocol project | Could establish actual conditional replacement and receipt/recovery across all participating writers | **Not authorized**: design server writer participation, atomic file primitive/backup, operation identity, recovery/replication and metadata ordering; schema/DDL/deployment might be needed. Legacy clients must participate or be restricted | Only after implementation and multi-writer proof could ADR protected overwrite be enabled |

Recommendation: retain A until an explicit decision. B is a concrete compatibility choice, not an unnoticed fallback; C is a separate project. Current branch does not alter canonical ADR0007 or remove capability checks.
