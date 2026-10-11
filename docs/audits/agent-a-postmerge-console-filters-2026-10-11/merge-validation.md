# A-POSTMERGE-46 — исходная проверка merge

Исходный merge: `5e90cdf5b997e478e3d6f13e7a3cddfb6b966baa`, tree
`a4678b453efa42920841f8ab7a92b3fd0643db98`. Activation
`5ba30684562df0c72b80aea1fa23fbc2091a7efc` меняет только документы назначения.
Проверка baseline опубликована до console feature: checkpoint `15bb5c2f`,
окончательная ограниченная диагностика `ad7f5228`.

Полный отдельный [baseline report](../agent-a-postmerge-revision46-2026-10-11/merge-validation.md),
[evidence](../agent-a-postmerge-revision46-2026-10-11/checkpoint-evidence.json),
[follow-up](../agent-a-postmerge-revision46-2026-10-11/followup-evidence.json) и
[close122](../agent-a-postmerge-revision46-2026-10-11/close122.md) сохраняются.
Результаты нового фильтра не подменяют результат исходного merge.

- Managed/Native Release: PASS. Затронутые регрессии: 26 PASS; первоначальный
  corpus SKIP затем проверен отдельным actual-worker сценарием обоих backend.
- Actual `--console`/GUI/SingleInstance/observer exit: 11 PASS на baseline.
- Native path-dialog acceptance/cancel/binding/owned JSON: 10 PASS.
- Main/editor resize/Escape: PASS. Existing mega-8 TIFF: main/editor grids,
  scrolling/full frames/edit-current/Undo — PASS обоих backend, источник неизменён.
- Existing TIFF→PDF corpus worker gate: PASS Managed/Native, независимый sample/
  geometry readback, owned working files=0. Это не production archive acceptance.
- Actual119 archive→disk: BLOCKED, «Нет права сохранения из архива.»
- SQL mega37315: fixture недоступен. Print chooser/cancel проходит с per-invocation
  printer; задания печати не отправлялись.

B45-CLOSE-122: `DEFERRED_BY_USER_TIMEBOX`, причина не установлена. Диагностика
остановлена после консервативных55.25 минут, в пределах максимума60 минут.
Исходные278 PASS/2 TIMEOUT сохранены; успешные scoped close циклы и framework
menu/capture controls не объявлены исправлением первоначальной ошибки.
Full3×backend, production/domain/device acceptance не закрыты; frozen R45 packages
сохранены. Console feature продолжен согласно прямому указанию пользователя.
