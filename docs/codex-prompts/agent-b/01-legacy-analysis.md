# Agent B / Step 01 — полный legacy analysis B14

Цель: до кода восстановить точную семантику output workflow.

## Sources

Пройди полные цепочки:

- SendDocumentsFromArchiveDialog + Extensions + resources;
- DocumentModelToSend;
- DocumentModelItemToSend;
- CreateDownloadControl;
- SendRightsHolder;
- DocImageToSendDALC;
- все `SendDocumentsOut` callers в MainForm/SubForm/DocControl;
- связанные helper/rights/settings/audit methods, найденные по цепочке.

Проверяй encoding legacy файлов.

## Обязательно установить

- archive source vs local source identity;
- document/image/page ordering;
- `ValidImages`, `HaveToSend`;
- selected pages/fragment;
- output PDF/TIF;
- color/mono;
- annotations/stamps;
- linked/related documents;
- raw/display/output names and extension/index rules;
- Email vs Download vs Print rights отдельно;
- aggregation of rights for batches;
- empty/mixed-rights behavior;
- snapshot facts vs mandatory pre-release recheck;
- DB reads/writes/audit side effects;
- cancel/error/duplicate-submit behavior.

## Артефакты

Создай только внутри allowed docs root:

- `legacy-analysis.md`;
- `implementation-assignment.md`;
- при необходимости `decision-candidates.md`.

Каждое правило должно иметь source file/method evidence. Unknown = unknown, не догадка.

## Exit criteria

- end-to-end source map завершён;
- все права/ordering/page/name semantics классифицированы;
- DB effects документированы, но не реализованы;
- неизвестные моменты изолированы;
- код Domain/Application ещё не написан;
- diff outside allowed roots = 0;
- checkpoint commit.
