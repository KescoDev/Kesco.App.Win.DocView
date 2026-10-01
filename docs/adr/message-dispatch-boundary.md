# Message dispatch retains its original transaction boundary

Status: accepted implementation of the existing legacy contract, 2026-10-01.

MessageDALC commits a message and recipient queue, then calls the outgoing
procedure outside that transaction. That procedure writes folder rules/recipient
labels and invokes a master launcher/UDP. Putting it into the preparation
transaction would alter visibility and cannot make external effects atomic.
Using QueryAsync for these writes would hide their failure/ownership contract.

DataAccess therefore exposes INonTransactionalDatabaseExecutor.ExecuteNonAtomicAsync.
It owns one pooled connection, timeout, cancellation, materialization and safe
errors, with no implicit transaction or retry. Once execution starts, a failure
can have committed effects. Confirmed prepare receipts survive dispatch failure;
Application stops further messages/removal and returns partial progress.

Production keeps the original procedure/launcher. The explicitly selected
synthetic-stand dispatcher checks the hash of the original outgoing procedure
and replaces only the unavailable master launcher with the existing delivery
procedure. It guards the dataset, queue and absence of external UDP registrations.
No DDL or automatic fallback. It emulates completion inline, not production timing.

Tests verify transactional prepare rollback, real nontransactional partial effects,
original delivery with rollback fixtures, and Application no-retry/no-removal.
Production transport and SQL2008R2 runtime validation remain open.
