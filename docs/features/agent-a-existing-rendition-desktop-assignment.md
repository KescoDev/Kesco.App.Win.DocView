# A-DEV-02 — контракт desktop rendition до реализации

Назначение: [A-DEV-02](../tasks/agent-a-existing-rendition-desktop.md). База
координатора `d1ad40799a12cb537c79eb1853199a33c249f3cc`; предыдущий принятый
tested срез `fc220bdbdcbfc083301ad6953dd1cabcd94959cc`. Этот документ — план,
не подтверждение выполнения или production parity.

## Проверенные legacy источники

Legacy root `cda8bc4eb27e7c72189ed40781b1d10cbebf1537`, Document gitlink
`cde65781b44a50b6abeef150baec2e23688e6cbd`. Источники read-only:

- `Kesco.Lib.Win.Document/Dialogs/AddDBDocDialog.cs`: `Edit` (341–404),
  `dialog_DialogEvent` / `AddImage` (935–1055), `buttonOK_Click` (778–859).
  Выбор существующего документа загружает его реквизиты/лица/связи; checkbox
  основного изображения доступен, если прежнее основное уже есть. Сохранение
  изображения и последующее сохранение лиц — разные наблюдаемые шаги.
- `Kesco.Lib.Win.Document/Components/SaveToArchiveComponent.cs`:
  `CallAbbDBDocDialog`, `Save`, `dialog_DialogEvent`. Один pending review,
  modeless окно, затем отдельные Work/message/navigation follow-ups.
  Пустой `SaveFromImageComponent.Save` не является рабочим маршрутом.
- `Kesco.Lib.Win.Data/DALC/Documents/DocImageDALC.cs:DocImageInsert` и
  `dbo.sp_ИзображенияДокументов_InsUpd` / `sp_Delete_ИзображениеДокумента`:
  [предыдущий полный анализ](document-save-printed-replacement-assignment.md)
  определяет полномасштабный insert, удаление всех matching form images,
  signature/output-history guards, server main fallback и сохранение файлов.

## Подключаемые варианты и authority

Standalone root `--demo-save` / `--demo-save-unc` предлагает добавить изображение
или печатную форму **в документ фактического завершённого receipt**. Числовой ID
не вводится. Перед открытием повторяется exact-operation recovery, затем чтение
полных текущих property/content facts из того же catalog/actor context.

Local picker передаёт существующий opaque import registration, принадлежащий
новому review; формат/страницы проверяет существующий worker preparation.
Поддерживаемые действия: NewImage и PrintedForm. Type fixture 1 имеет form 7;
для других типов печатная форма явно недоступна. Editing capture, ordinary
ReplaceImage, CopyImage, native merge/delete, B14 и native follow-ups не подключаем
как побочный эффект этого UI. Никаких новых SQL read/write targets или RPC.

Выбор действия/Main сохраняется в переносимом состоянии. После выбора источника
создаётся один immutable DocumentSaveRequest с новым OperationId, полным
DestinationBaseline, прежними реквизитами/лицами и отсутствием новых links/fax/
native actions. Existing DocumentRenditionSaveViewModel выполняет admission,
повторную проверку после warning и единственный submit. Изменение target не
восстанавливается автоматически новым baseline: требуется заново открыть review.

## Review, visual и ownership

Окно повторяет expanded AddDB composition: слева readonly Документ/Лица,
справа Описание/Изображение/Связи, внизу Сделать основным, OK/Отмена.
Native capability-пункты не получают stand IDs. Короткий текст показывает,
добавляется ли первая форма или заменяются все старые изображения данной формы,
и выбранную судьбу основного. Перед заменой требуется отдельное явное согласие.
Данные документа показаны только в UI; в логи/Git реквизиты не выводятся.

Подтверждение замены не разрешает discard. Отдельный существующий draft review
закрывает только affected открытый shared editor; busy/Cancel сохраняют его.
Окончательный all-or-nothing owner-free group reservation остаётся в существующем
StandDocumentSaveBoundary.DispatchAsync (максимум 8 affected owners). Не вводим
второй reservation или новый движок сохранения. Старые canonical files,
operations и replacement history остаются в существующем private catalog.

Root владеет командой/результатом; adapter — actual HWND и заимствованным runtime;
view model — registration и дочерними observed tasks. Actual result захватывается
**до** cleanup. Unresolved ordinary/subset блокирует rendition, unresolved
rendition блокирует все writes по принятому C1 execution gate. Recovery использует
точный retained OperationId, без повторного submit и discovery чужих операций.
Reopen сохраняет scope/receipt; child drain идёт до shared host/runtime.

После complete обновляем readonly текущий content из actual committed facts;
прежний редактор не checkpoint/reset. Partial/Unknown остаётся отдельным
состоянием, обычные положительные IDs не означают успех. Явное missing-group
completion использует уже существующее recovery окно и confirmation.

## Проверки после всей логики и компоновки

Focused regression tests: immutable target/source, stale до/после warning,
double-submit/Cancel, rights/signature/type/history, retained late observation,
failed cleanup/root-close и C1 interleaving обоих направлений. Actual-worker:
first/repeated printed, multiple matching/main/secondary/sole и MakeMain branches,
exact lost-response recovery/completion/reopen, неизменность исходника/старых files.

Новые supervised GUI local/marked UNC используют неизменные shared supervisors,
finite deadlines, actual child/root exit и private evidence. Общий стенд сначала
проверяем на занятость Б; никакие чужие процессы не закрываем. После форматирования
и сборки — targeted tests, GUI debug, один полный unfiltered SQL/save suite и
discovery/TRX reconciliation. Первые failures сохраняем. Финальные validation/
handoff/candidate forms содержат точные implementation/tested/report SHA и gates.
