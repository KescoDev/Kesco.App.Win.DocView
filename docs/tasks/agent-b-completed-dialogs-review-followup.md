# B-UI-04 — follow-up B04-R1: общий стенд

Это correction текущего B-UI-04, не новый visual/functional этап. Основание:
[review](../audits/agent-b-completed-dialogs-review-2026-10-07.md).

1. В собственном `tools/validation/ui-parity/**` выполнить новый process/fixture
   preflight **после каждого** успешного acquire
   `Global\\DocView.AgentAB.StandLease`: normal, new и abandoned. Если inventory
   или ownership нельзя достоверно прочитать — fail closed до запуска case.
2. Перед записью release-success подтвердить actual exit своего probe и известных
   descendants, затем сохранить финальный релевантный inventory. Возврат mutex
   без доказанного reusable stand не считать успехом. Не завершать чужие процессы,
   не менять ACL/shared supervisor и не ждать с занятым UI вместо независимой работы.
3. Добавить/обновить только focused guard regression на normal-acquire race,
   abandoned acquire, unreadable inventory, живой точный owned identity/descendant
   и успешный clean release. Сохранить первый failure. Не повторять full2141,
   31-state GUI matrix, SQL или прежние visual captures.
4. Product `651c11c597447a40b71d83008df420515fe89bf0`, evidence
   `2192fce73b03a1d5ab7afdb2814574dcc4be38af` и все 31 View не менять.
   `SearchDocumentPickerWindow.cs` frozen pending coordinator transfer; lifecycle
   не исправлять.
5. Дополнить существующий handoff/report точными tool/test/report SHA и
   executor-reported focused result. Ordinary push только
   `codex/agent-b-legacy-ui`, затем ждать review.

Screenshots/evidence остаются только в B branch и не входят в integration/main.
