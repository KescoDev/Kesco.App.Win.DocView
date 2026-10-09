# DIV-203 proposal — captured editor copy is a new destination rendition

ID checked free in the canonical register before implementation. Agent decision under the user's standing delegation; coordinator owns canonical integration.

Source: legacy cda8bc4 `DocControl.SaveNew2019` / `AddDBDocDialog` full save chain / `DocImageDALC.DocImageInsert404`, with a prepared file and NULL image IO input. This differs from `DocImageCopy525` / master.CopyDocImage, which replicate one existing image to another archive and retain its identity.

Decision: native CopyImage consumes the same already-owned transformed output as SaveAs/AddImage and creates a new image in the explicitly captured destination via the full original insert matrix. It is not replication/move, does not overwrite the source, and has no source checkpoint. Destination properties/persons follow the full original AddDBDoc chain. Recheck source and target whole revisions and authority before one dispatch. Source/destination physical evidence uses the existing artifact/staging/journal owners; failures never replay the RPC.

Consequences: copying within/across documents is explicit and preserves edits/subsets. File replacement, previous printed rendition replacement and native remainder remain gated when conditional source protection is unproven. No new SQL field, audit assignment, server workflow or outer transaction.

Verification: same/different destination, source/target stale or revoked, full insert parameters, no source mutation/checkpoint, exact new output IDs, original persons continuation, cancelled/uncertain response, recovery without content replay. Local fixture success cannot prove real domain parity.
