# Agent B — B14 integration gate (coordination hold)

Дата: 06.10.2026. Ветка: `audit/codex-agent-b-b14-output`.
Review: `docs/audits/agent-b-b14-03-correction-review-2026-10-06.md`.
Checked completion: `25dc81831cf1a670d4563da38574d349ee3b102a`.

## Уточнение координатора 06.10.2026 — отдельное назначение WEB-EVAL-01

Этот hold продолжает запрещать B14 integration. Независимое исследование и
prototype разрешены новым [WEB-EVAL-01](agent-b-browser-engine-evaluation.md)
только в его двух roots. Указания ниже о полном простое/пустом whitelist
не распространяются на этот новый task. Production B14 не активирован.

## Статус и цель

B14.03-C1 принят; B-R1/B-R2 закрыты. **Новый implementation slice сейчас не
активирован.** Задача фиксирует точную границу ожидания, чтобы не начать
пересекающуюся работу и не выдумать production contract.

Это не задание «занять 6–8 часов». Пока prerequisites ниже не опубликованы,
правильный результат — сохранить branch/code неизменными, получать coordinator
updates своей ветки и не создавать completion handoff.

## Source-backed причина gate

- `docs/features/document-output-filesystem/integration-guide.md` указывает, что
  `IEditingArtifactLease` не даёт technical reader, а B13 save path/VerifyAsync
  сами по себе не являются lifetime pin.
- Нужный finished-byte borrow/read seam находится в current B12/B13 owners:
  `ProcessEditingArtifactProvider.Output.cs` / B13 artifact ownership. Эти файлы
  и save lifecycle принадлежат Agent A.
- Реальные fresh release facts, legacy LogDownload-before-mark/output, exact five
  server write targets, stamp/native fidelity, shared DIV и GUI/startup composition
  также остаются у A.
- `docs/features/document-output-disk/decision-candidates.md` сохраняет для
  Download политику CopyName; editor Replace/YesNo не переносится в batch.
  Нельзя самовольно добавить replace/skip/cancel enum или новое UI behavior.
- Current local adapter intentionally не обещает UNC/cloud/removable, hostile
  ancestor replacement, crash/power-loss durable evidence или arbitrary long paths.
  Эти gates нельзя «закрыть» synthetic test-ом без отдельного source-backed scope.

## Prerequisites для будущей activation

Координатор должен опубликовать отдельный executable task только после того, как
доступны и указаны точными SHA/paths:

1. A-owned finished artifact lifetime seam: уже открытый immutable read handle
   или эквивалентный owner hold, exact length, single transfer/release contract,
   no reopen by path и no full buffering.
2. A-owned current release-facts source: exact item/revision/rights availability
   и разрешённый existing server-visible read pattern без нового SQL workflow.
3. Архивный admission/audit contract: LogDownload до mark/output, исходные пять
   client write targets, server-owned employee/time fields и local no-audit.
4. Shared DIV entries для observable safety changes, если production wiring их
   активирует; один registry у A, не второй registry в B roots.
5. Composition owner и whitelist для wiring/recovery lifetime; точное разделение
   файлов A/B без одновременного изменения одного root.

Наличие одного A commit, интерфейса без owner или simulator DTO не считается
открытием gate.

## Что делать сейчас

1. Получить latest updates только своей origin branch обычным fast-forward либо
   обычным merge собственной истории; no force/import другого агента.
2. Прочитать актуальные AGENTS, START-HERE, coordination-state и этот task.
3. Не менять source/tests/docs по собственной инициативе и не создавать
   `integration-gate-handoff.md`.
4. Не начинать B15/B16, Email/Print, startup/UI/SQL/Imaging/B13 integration,
   production deployment либо общие реестры.
5. Ждать отдельной coordinator activation в START-HERE/state. Промежуточный push
   или появление A HEAD сами по себе не активируют работу.

## Whitelist

До activation whitelist пуст: **0 файлов к изменению**.

После activation действует только новый task и его явный whitelist. Этот файл не
даёт разрешения менять даже семь исторических B roots. Coordinator-owned
AGENTS/tasks/state/START-HERE исполнитель не редактирует.

## Forbidden fallbacks

- новый private artifact store или duplicate B13 owner;
- open/read по path после окончания source hold;
- `ReadAllBytes`/whole-document buffering;
- fake «production» rights/audit/stamp/codec evidence;
- новые DB reads/writes/schema/procedures/compensation;
- import/cherry-pick/merge Agent A branch;
- durable ledger, UNC/cloud/long-path/hostile namespace promises без assignment;
- PR/comments/tags/main/codex/docview-rewrite/submodule changes.

## Expected handoff и DoD

Reserved future path:
`docs/features/document-output-filesystem/integration-gate-handoff.md`.

**Не создавать его до явной activation**. После activation будущий task
переопределит exact steps/checks/DoD. Текущий DoD ожидания:

- B14.03 accepted code сохранён без изменений;
- нет нового commit/push только ради acknowledgement;
- нет пересечения с Agent A B13;
- latest coordinator task/state периодически прочитан;
- named gates не выданы за PASS.

Если локальная ветка содержит незапушенную работу вне этого задания, не удалять и
не прятать её; сообщить exact blocker. Иначе просто ждать.
