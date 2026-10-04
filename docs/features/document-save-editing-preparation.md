# B13 — подготовка captured shared editing draft

Задание logic-среза, 05.10.2026; часть [save assignment](document-save-assignment.md).
Основа legacy: `DocControl.SaveNew`/AddDBDoc presave готовят captured page selection
до server call. Современный B12 уже имеет единственный owner/queue, native writer,
подписанные baseline и отдельное borrowed preparation evidence. Их нельзя обходить
получением поздней версии graph или передачей UI произвольного filepath.

## Реализация

1. Стабильный opaque DraftId существует у session/borrowed owner. Он не является
   archive image ID, SQL revision, разрешением или file token.
2. Общий DocumentSavePreparation владеет 16 retained operations и всеми
   transferred leases. Local route сохраняет one-shot import. Shared route
   требует exact already-published registry owner: origin, полный image/property
   baseline, DraftId и captured graph revision. Не создавать owner заново, если
   исходный уже закрыт. Current authorization повторяется в session queue.
3. Registry резервирует источник только на время preparation (не на весь SQL save),
   запрещает close/stamp на этом промежутке и наблюдает завершение при shutdown.
   Одновременно восемь owners максимум, одна preparation на image. Gate не
   удерживается при IO. Все ожидающие task наблюдаются, отмена не бросает worker.
4. Internal typed queue request готовит captured selection/format/options/native
   fragment в consumer B12, с его пяти минутным deadline включая ожидание.
   Snapshot recipe — Domain metadata: included pages в captured order, их annotations,
   новые output choices. Original graph/revision/history/dirty не меняются.
   Подпись/DB stamp на source image запрещают физическую preparation как в B12.
5. Созданный новый output lease передаётся owned receiver **до** validation/recheck,
   чтобы failed/cancelled candidate не потерялся. Borrowed original/session-owned
   outputs не передаются и не удаляются. Session возвращает только internal
   completion; view notifications содержат прежний metadata snapshot без lease.
   После geometry/format/count/hash и current-baseline recheck B13 возвращает
   DocumentSaveArtifact. Поздняя отмена/failure оставляет lease в preparation owner
   до доказанного pre-dispatch abort/reconciliation.
6. После queue preparation session разрешает дальнейшее редактирование: output уже
   immutable независимый файл. Прежний captured receipt не разрешает обнулить dirty
   более новой версии. Native checkpoint/durable transfer реализуются отдельно;
   до этого desktop/archive Save остаётся не подключён. Simulator не меняет source SQL.

Не переиспользовать B12 PreparedOutput как persistent receipt: graph mutation/close
invalidates его и удаляет session-owned файл. Новый transferred output принадлежит
B13, поэтому неизвестный RPC сохраняет его независимо от последующих UI revisions.

## Проверки после всей logic/visual B13

Source mutation/close/stamp race, stale/wrong origin/revision/DraftId, selection/order/
annotations/crop/options, unsupported DB stamp/fidelity, alias/cancel/failure ownership,
bounded admission, shutdown drain, output retention и отсутствие dirty/history reset.
Во время logic — format/build и существующие regressions; новые tests/GUI позже.
