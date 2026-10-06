# Agent A — review B13-FBR finished artifact borrow

Дата review: 06.10.2026. Ветка: `audit/codex-agent-a-remediation`.
Проверенный completion SHA: `7b22e056a2eac3ec099cf8b8b89b225f1ddd04d0`.
Code/validation SHA: `8b4589cae62bf8b0de27d791307d814c65baadb6`.
Assignment SHA: `26d74b1e440414bc6710fd8ebe30379d7c08c4cc`.

## Решение

**Принято.** B13-FBR закрывает назначенный technical prerequisite: existing
A-owned sealed artifact owner теперь предоставляет internal one-shot transfer
уже открытого async read-only `FileStream`, exact length и отдельного owner hold.
По source/diff/ownership audit дефектов, выхода за whitelist или невыполненных
критериев текущей задачи не обнаружено.

Это решение не принимает production B14 wiring. Fresh release facts, archive
LogDownload/audit/mark admission, shared DIV и composition ownership остаются
named gates; Agent B сохраняет coordination hold до отдельной activation.

## Независимо проверено

- Диапазон `ec390f7c72b7e1a52ce5b85a32d319a623837c97..7b22e056a2eac3ec099cf8b8b89b225f1ddd04d0`:
  3 commits, ровно 7 файлов, все внутри whitelist B13-FBR.
- `ValidateSaveArtifactUnderLock` переиспользуется новым borrow и existing
  `RetainSaveArtifactAsync`; token/format/pages/bytes/SHA и registered owner
  проверяются до reader admission.
- `resourcesSync` удерживается только для metadata/reservation; filesystem I/O и
  await под ним отсутствуют. Existing `ArtifactLease` reader gate берётся до
  private open и удерживается до explicit hold release.
- Owner открывает только private registered target с `FileAccess.Read`, async /
  sequential handle и `FileShare.Read`; actual length и position проверяются до
  transfer. Path/byte[]/DB authority в wrapper metadata не выдаются.
- Reservation снимается только после двух фактов: hold освобождён и actual safe
  handle закрыт. Per-borrow `reservationReleased` не позволяет старому callback
  удалить reservation следующего borrow с тем же token.
- `Transfer<T>` сериализован с cancellation/dispose, допускает один successful
  synchronous constructor commit. Throw/null оставляют ownership wrapper; после
  success wrapper больше не закрывает consumer handle.
- Pre-transfer cleanup независимо пытается закрыть stream и освободить hold;
  fault сначала наблюдается, следующий explicit Dispose повторяет только
  незавершённый step. Transferred hold release сериализован и idempotent.
- Форма transfer `(FileStream, length, releaseHold)` статически совместима с
  принятым B `FinishedDiskOutputArtifact.BorrowLocal/BorrowArchive`; A не импортирует
  B contracts и не открывает path в будущем consumer.
- Семь Agent B roots, coordinator files, Application/Domain, original save store /
  coordinator/runtime/UI, Imaging/worker, DataAccess/Persistence/schema,
  projects/packages/gitlinks не изменены.

Проверка выполнена через GitHub source/diff/ownership audit. Координатор не
перезапускал Windows worker, SQL stand или full regression; runtime claims ниже
являются executor-reported evidence.

## Claims и evidence

| Claim | Source-аудит | Итог |
| --- | --- | --- |
| Exact sealed artifact only | shared predicate + mismatch paths | Подтверждено |
| Already-open immutable reader | private open after guard/gate, no write/delete sharing | Подтверждено |
| One active borrow / no ABA | token reservation + per-instance retirement flag | Подтверждено |
| Independent close/hold cleanup | wrapper state machine and callbacks | Подтверждено |
| No B14/SQL/UI wiring | full changed-file list | Подтверждено |
| Native length/hash, Windows mutation refusal | named actual-worker tests | Assertions присутствуют; execution reported |

Reported Agent A results: Release build 0 warnings/errors; focused ownership /
architecture/MVVM profile 59/59 PASS including 35 new cases; final unfiltered
1821/1821 PASS, 0 FAIL/SKIP, native exit 0, supervisor NormalExit. Earlier red
runs and unrelated two-second ownership timeout сохранены в validation и handoff;
они не переименованы в независимо исправленные coordinator defects.

## Source backing и границы следующего решения

- Legacy baseline `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`.
- Data gitlink `e04c55a34e04b207020138eadbacd9336fee0159`.
- Document gitlink `cde65781b44a50b6abeef150baec2e23688e6cbd`.
- B accepted code `25dc81831cf1a670d4563da38574d349ee3b102a`,
  coordination HEAD `a3ab6145f55707af61c564f5ec096527e3ee6609`.
- Handoff: [agent-a-b13-finished-artifact-borrow-handoff](agent-a-b13-finished-artifact-borrow-handoff.md).

Следующая задача не добавляет production code. Она должна точно установить
существующий release-facts read pattern, audit/mark admission и cross-agent
composition boundaries, а observable safety decisions записать в единственный
DIV registry. Только после отдельного review этих доказательств можно назначать
implementation/wiring и активировать Agent B.

