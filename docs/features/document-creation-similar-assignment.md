# B13 — original Similar lookup для нового документа

Common original RPC/result mapping и исправление существующего B11 matcher:
[current source correction](document-similar-pattern-restoration.md). Ниже сохраняется
creation-specific original ID0, capacity и whole-stage acceptance.
Source-based задание05.10.2026, до кода. Прочитаны AddDBDocDialog608–638,
DocumentDALC.GetSimilarDocs1360–1388, SelectDocDialog constructor/SearchType
и полный snapshot sp_ПохожиеДокументы. Связано с DIV-070/074 и новым правилом
неизменности server-visible access patterns; existing B11 own-query adapter
не объявляется original B13 call.

## Контракт реализации

- Creation-only query содержит captured unique actor и normalized creation
  candidate. Нет fictitious persisted snapshot/DocumentReadContext с ID0.
  Единственный original RPC передаёт **@КодДокумента Int value0** ровно как
  GetSimilarDocs: original new-document exclusion parameter, не saved ID.
- Procedure name `sp_ПохожиеДокументы`, original @КодТипаДокумента Int,
  @НомерДокумента NVarChar, @КодыЛиц NVarChar, @ДатаДокумента DateTime NULL либо
  midnight, @КодДокумента Int. TypeDefault **не передаёт** @УсловиеПохожести;
  PersonsAndDate передаёт TinyInt0, Date передаёт TinyInt1. Size inference остаётся
  original ADO.NET, нет XML SQL wrapper, outer transaction, schema change/retry.
- Original CSV declared nvarchar(100) ограничивает native путь. Если captured
  positive distinct IDs не помещаются полностью, явная CriteriaCapacityExceeded
  **до RPC**; не передавать обрезанный список, не находить по части input и не
  выдавать пустой successful result. Unicode number передаётся original wire type;
  original server varchar conversion/normalization остаются на сервере.
  B11 также восстановлен на original RPC с actual exclusion ID; оба пути используют
  [общий provider mapper](document-similar-pattern-restoration.md), без XML matcher.
- Original rows содержат права/есть-данные и оба type captions. В provider после
  получения original результата, **до** Domain/Presentation, исключить Права!=1
  (DIV-070); не выводить hidden IDs/counts/captions. Значения flags0/1, IDs,
  field limits и duplicates проверяются. Selection не authorizes native save.
- DataAccess добавляет exact typed **read-only bounded procedure** primitive:
  async sequential row consumption, максимум4096 original rows, затем закрытая
  capacity error без partial rows. Не применять этот primitive к file mutations:
  cancellation reader может прервать RPC. First result set полностью завершается,
  late server failure не превращается в success. No reader/connection выходит
  из assembly; DataAccess владеет command/connection/deadline/cleanup.
- Application:1active+16waiting,30sincluding queue, caller-owned task, no Dispatcher/
  retry/background fire-and-forget. Review structurally valid; query использует
  normalized candidate, raw input остаётся unchanged. Bounded immutable visible
  metadata snapshot сортируется по actual ID и допускает lazy visual/pages.
  Изменение draft/mode требует нового поиска; selection recheck rights/properties
  отдельно перед dispatch. Не писать Found/Work/Persons.
- Логирование только typed operation/closed outcome/timing/type. No SQL, CSV,
  requisites/persons/result names или original payload в diagnostics.

## Stage acceptance после всей B13 logic/visual

Exact types/value0/NULL/midnight/omission, native RPC without transaction,
overflow before dispatch, result-limit/late error without partial success, hidden
results absent, flags/mapping/duplicate validation, unchanged input, mode switch,
cancel/deadline/queue/late results. Original SQL stand fixtures rollback;
master/native file procedures не нужны и не вызываются этой read-only проверкой.
GUI Similar new/existing selection, explicit overflow warning and preserved input.
Production SQL2008R2/collation parity остаются самостоятельной приёмкой.
