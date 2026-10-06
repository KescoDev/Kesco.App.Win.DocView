# Agent A — review B13-RD recovery desktop

Дата review: 06.10.2026. Ветка: `audit/codex-agent-a-remediation`.
Проверенный completion SHA: `f68a1e9186335a20929c787ff2264a4f0f7d1d53`.
Code/validation SHA из handoff: `c7e02aa49e796991f52f70043aeda004d243460a`.
Assignment SHA: `6bd61c7de48f06d979e1e4272bb09ae33aa9fc4d`.

## Решение

**Принято.** B13-RD закрыт в границах назначенного desktop/stand slice. Новый
функциональный этап не смешан с исправлениями: по фактическому diff и исходникам
дефектов, регрессий, выхода за whitelist или невыполненных критериев текущей задачи
не обнаружено. B13 в целом остаётся InProgress; native SQL/master/file parity,
fresh-process trusted-handle recovery и production composition этим решением не
объявляются готовыми.

## Что проверено независимо

- Диапазон `4b34531ad0cca91f56ffaa775cf8d12316d984c6..f68a1e9186335a20929c787ff2264a4f0f7d1d53`:
  6 commits, 18 changed files; все изменения находятся в whitelist задания.
- Семь Agent B roots, coordinator-owned files, Application/Domain save contracts,
  Infrastructure/DocumentSave, DataAccess/Persistence, Imaging/worker, schema,
  projects/packages, legacy gitlinks и submodules в diff не изменены.
- Реальные WPF recovery/confirmation windows используют existing exact operation,
  modeless ownership и отдельные read-only refresh / explicit completion actions.
- `DocumentSaveCompletionViewModel` требует fresh current review и explicit approval,
  создаёт fresh AttemptId и не превращает recovery в повторную публикацию content.
- Stand desktop сохраняет actual partial/Unknown result, exact IDs и original
  runtime owner; reopening в выполненном slice является честно обозначенным
  same-process runtime restart, без directory scan или нового save dispatch.
- Cancellation/close paths владеют и дренируют prompt/window/commands; native
  continuation остаётся unavailable, optional native follow-ups не вызываются.
- Test и GUI scripts проверяют source hash, exact operation/document/image IDs,
  одну canonical content publication, prefix non-replay и finite owned PID exit.

Проверка была source/diff/ownership audit через GitHub. Windows GUI, SQL stand и
actual-worker команды координатор повторно не запускал; их результаты ниже являются
executor-reported evidence, а не независимо воспроизведённой runtime проверкой.

## Claims против evidence

| Claim handoff | Проверка | Результат |
| --- | --- | --- |
| Read-only recovery не выполняет Save/Continue | VM/stand source и named portable tests | Подтверждено статически |
| Explicit completion требует fresh approval | VM, confirmation interaction, stale/race tests | Подтверждено статически |
| Exact IDs и completed-prefix не переигрываются | runtime tests и worker assertions | Код и assertions присутствуют; runtime result reported |
| One canonical content publication | actual-worker test assertions | Assertion присутствует; runtime result reported |
| Close/cancel дренирует owned UI | WPF lifetime source и supervised script | Подтверждено статически; GUI result reported |
| Scope не пересекает Agent B | полный changed-file list | Подтверждено независимо |

Reported Agent A results: Release build 0 warnings/errors; focused profile
59/59 PASS; final portable profile 55/55 PASS; final unfiltered 1786/1786 PASS,
0 FAIL, 0 SKIP, native exit 0, supervisor NormalExit; четыре supervised GUI runs
PASS. Первый full run на том же коде имел один timeout в untouched
`SourceLookupLifetimeTests`, затем isolated 5/5 и identical-code full rerun
1786/1786; факт сохранён и не переименован в исправленный дефект.

## Source backing и сохраняемые gates

- Legacy baseline `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`, Data gitlink
  `e04c55a34e04b207020138eadbacd9336fee0159`, Document gitlink
  `cde65781b44a50b6abeef150baec2e23688e6cbd`.
- Сопоставлены `Dialogs/AddDBDocDialog.cs:818–852`,
  `Components/SaveToArchiveComponent.cs:141–208`,
  `Components/SaveFaxComponent.cs:22–28`; modern UX остаётся под DIV-132.
- Handoff: [agent-a-b13-recovery-desktop-handoff](agent-a-b13-recovery-desktop-handoff.md).
- Текущий B14 integration gate: Agent B current HEAD
  `a3ab6145f55707af61c564f5ec096527e3ee6609`; B ожидает A-owned finished-byte
  reader/hold seam и другие production prerequisites. Acceptance B13-RD само по
  себе этот gate не открывает.

## Следствие

Следующее A-задание ограничено первым конкретным prerequisite B14: безопасным
borrow seam уже готового B13 artifact. Оно не включает B14 wiring, release facts,
SQL/audit, startup/UI или новый output store. Agent B остаётся на coordination
hold до отдельного review этого результата и последующей явной activation.

