# Agent B — START HERE

B-UI-04 опубликован и проверен на head
`07b5f5db5b6c06873154e3b5ab02655c080a9dd9`.
[Review](../../audits/agent-b-completed-dialogs-review-2026-10-07.md) принял
visual source/evidence в 96-DPI SOURCE_REFERENCE_ONLY scope; это не production
integration или full legacy parity.

Активен только [B04-R1 follow-up](../../tasks/agent-b-completed-dialogs-review-followup.md):
исправить post-acquire preflight и финальное доказательство отсутствия собственных
survivors в `tools/validation/ui-parity/**`, выполнить focused guard regression
без повторения 31-state GUI matrix/full2141.

Product `651c11c597447a40b71d83008df420515fe89bf0`, evidence
`2192fce73b03a1d5ab7afdb2814574dcc4be38af` и все Views не менять.
`SearchDocumentPickerWindow.cs` frozen pending exact transfer к А; lifecycle
не исправлять. Screenshots остаются только в B branch. Ordinary push только
своей ветки, затем ждать review.
