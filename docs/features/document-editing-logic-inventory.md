# B12 — карта логики перед подключением WPF

Срез 04.10.2026, HEAD `c471f8d`. Это source inventory, **не** приёмка B12,
не native fidelity/performance proof и не подтверждение production parity.
Это исторический inventory до visual/tests. Текущий статус B12.01/.02 —
StandVerified для admitted capabilities; [приёмка и оставшиеся gates](document-editor-acceptance.md).
Порядок [задания](document-editing-assignment.md): логика → visual → tests/GUI.

## Реализованные assigned contracts

| Сценарий | Реализация и вход | Оставшееся подключение/приёмка |
| --- | --- | --- |
| Рабочая копия и source identity | Application DocumentEditingSessionFactory/OwnerRegistry; ProcessEditingArtifactProvider: private sealed copy/hash/metadata, max owners/artifacts/bytes | WPF attach/detach, реальные multi-view/source race/cancel/cleanup tests |
| Страницы и shared undo | Domain DocumentEditingState: order/insert/delete/restore/rotation/flips/crop/colour/format, bounded deltas; queue rechecks baseline | WPF controls/input/import picker; whole-action/history/empty graph tests |
| Selection/move/resize | Core EditorPageSelectionViewModel и EditorAnnotationInteractionViewModel, captured revision/native bounds, current-frame gate | Canvas/input/capture/Esc/outline, coordinate and stale tests |
| Навигация/масштаб | Core Navigation/Display и EditorDisplayGeometry, source grid, independent XY, visited-page metadata, explicit physical facts | View metrics/native monitor metadata adapter, scroll/zoom/input; large-list/mapping/monitor tests |
| Lazy current/visible pixels | Core EditorViewportLoadCoordinator, current metadata→frame→up to32 rows, one pending wake; Application bounded native requests/cache guards | Virtualized WPF lane and frame, source/notification revalidation wiring; loop/cancel/budget/call-count tests |
| TIF/PDF заметки | Lazy native inspect, Wang typed/opaque passthrough, PDF own editable vector profile, common history/author/visibility/output, portable detached dialogs | Style/group dialogs and note tools; binary/encoding/typography/native appearance/undo/GUI acceptance |
| Пакет параметров | Domain EditingOutputOptions, captured ApplyEditingOutputOptions and Core command, one delta/revision/history | Local checked-value Apply dialog; atomic/grey/stale tests |
| Native file preparation | TIF/PDF writers, streaming mixed raster/PDF/TIFF, source hash/read guards, predetermined geometry receipts/reopen; Core PrepareOutputCommand | Button/status showing preparation only; independent reader, original hash, native pixels/resources/fault/performance tests |
| DB stamps/DSP | Application Catalog/Placement/Commit/Overlay/PageComposer, separate SQL ports, clean reservation and shared history; Core chooser/placement/workflow models | WPF chooser/pointer interaction and B11 surface actions; SQL/source/CAS/pixel/receipt tests |
| Dirty leave/signing/shutdown | Core DocumentEditingHostService + editor transition/signing guard, current revision review/discard/cancel; Save explicitly unavailable | Cancellable finite WPF prompts; main/separate-view close, external conflict and source-owned cleanup GUI |

## Scope и capabilities, которые нельзя маскировать

- Actual archive replacement/save/confirmed receipt/dirty checkpoint — B13,
  не незавершённая temp-preparation функция B12. До B13 Save choice честно
  отказывает и сохраняет dirty owner. Не называть PrepareOutput сохранением.
- DB-stamp physical export — B14/B17; signed/stamped source guards нельзя
  обходить empty overlay или fake NoStamps. Initial stamp SQL write сохраняет
  исходные B11/12 rights/clean-source rules; generic source move UI выключен
  product settings и не добавляется лишь для доступа к unused DAL methods.
- `SendDocumentsFromArchiveDialog.ApplyChanges` — единственный найденный
  multi-document subscriber, B14/B15 output/mail selection. Здесь нельзя
  применять значения к произвольным open owners или обещать общий file commit.
- Native capabilities имеют explicit fail-closed boundaries: source orientation/
  density/profile/bit-depth/foreign PDF actions/forms/fonts/opaque block handling
  определены feature assignments и DIV. Например, retained Wang notes with
  original TIFF orientation!=1 не объявляются editable conversion; PDF→TIFF Keep
  допускает только канонические representable notes, а Burn имеет отдельный AP
  admission. Unknown DPI не подставляется. Не расширять capabilities silently
  и не выдавать build/reopen by same writer за независимую fidelity проверку.
- Новые tests могут обнаружить дефекты/неполную реализацию. Их исправления
  обязательны до StandVerified; наличие classes не основание закрыть сценарий.
- Full-page pixel cache default OFF. Current frame/visible thumbnail/worker
  scratch caches и visited-page scalar view metadata имеют отдельное владение.

## Следующий visual pass

C# WPF editor surface/window: верхние группы page/zoom/order/undo/selection/tools/
output settings, слева recycled thumbnails и splitter, большая страница справа,
status/busy/error и owned child dialogs. Примерно80% source composition;
main window maximized/25% left pane preference не менять. Reuse trusted pack PNG
icons; no legacy resx/native fonts/SQL/IO in input handlers. Platform adapter
переводит coordinates/metrics и await owned Core/Application workflows.

Все открытия/close/dropdown/picker должны иметь observed tasks и finite scopes.
После полного visual: написать весь B12 automated/native/SQL/simulator/finite
GUI corpus, debug и только затем отметить проверенные сценарии. Legacy screenshots
и stand artifacts transient, не коммитить; independent reader/performance evidence
требуются отдельно от shared-library reopen assertions.

## Текущий промежуточный desktop срез

`433521a` добавил поверхность/ленивую ленту/captured style и Apply dialogs.
Следующее подключение вводит common UI-context host, explicit readonly editor
entry, independent captured editor windows, pre-teardown shutdown review и
root-queue file/UDP revalidation. Shared signing preparation дополнена DIV-117.
Последующие изменения подключили main embedded transition, conservative monitor
metadata, import/groups/stamps/context menus. Общий guard выполняется до замены
workspace/variant, отказ восстанавливает выбранную строку/реализованный узел;
контекстные рабочие dialogs используют DIV-119. Existing regressions/build не
заменяют новые B12 functional/native/GUI/performance cases; статус пока
InProgress, этап приёмки должен отдельно подтвердить все строки inventory.
