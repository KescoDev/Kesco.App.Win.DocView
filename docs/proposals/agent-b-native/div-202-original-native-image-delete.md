# DIV-202 proposal — original native image deletion consistency

ID checked free in the canonical divergence register before implementation. Decision by agent B under the user's standing delegation; canonical register integration belongs to coordinator.

Source: legacy cda8bc4 `DocImageDALC.Delete550`, original one-Int `sp_Delete_ИзображениеДокумента`. Exact installed body read-only 09.10.2026, SHA256 E08B4C063C5433034C326AEB401AE092E94F493935363A51F79986ACD5AA4A0D. The source guards main/any signature/history before its transaction, commits deleted-history insertion and image deletion together, then separately updates document main/audit. It has no revision/CAS/operation-ID input and no output operation receipt.

Decision: invoke this original unconditional exact-ID command once after fresh whole-facts/history admission and the existing editor-owner reservation. Do not pretend that the client preflight or reservation coordinates legacy writers. Independently verify the original metadata/audit effects after a normal response; retain exact encrypted receipt in the existing private journal. A missing response, conflicting postcondition or failed receipt write stays Unknown. Restart never replays the procedure; absence alone is not operation proof. No direct physical file deletion, new columns, triggers, output parameters or outer transaction.

Consequence: image deletion retains original concurrency semantics while making partial/unknown effects explicit. In-place file/remainder replacement remains governed by ADR0007's stronger conditional capability and is not enabled by this decision. Cross-process/server atomicity is not claimed.

Verification required before scoped closure: stale/revoked/signature/history rejection before RPC; exact original descriptors; normal postcondition/deleted receipt; post-commit failure/response loss/restart without replay; actual existing journal worker ownership/ACL and editor reservation; native domain acceptance separately recorded.
