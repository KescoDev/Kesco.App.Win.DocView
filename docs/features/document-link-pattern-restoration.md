# B11 — исходные native link patterns

Задание05.10.2026 перед исправлением DIV-075/078. Полностью прочитаны
DocLinksDALC.CheckDocLink465–512/AddDocLink522–534/ChangeParentDocLinkOrder /
ChangeChildDocLinkOrder/DelLink, AppEnvironment.CheckLinkDoc и source
sp_CheckDocsLink/sp_MakeDocsLink. Original native desktop создаёт **general**
links с @FildID Int DBNull; mutation field links принадлежит server web forms.

## Исправление явного server-visible расхождения

- Убрать собственный Graph walk и client serializable/range-lock transaction
  вокруг original procedure. Native check — exact unqualified sp_CheckDocsLink,
  два original Int inputs, @ReturnValue Int ReturnValue, field input **omitted**.
  После полной обработки RPC получить0/1/2/3; cycle payload не материализовать
  и не передавать клиенту (DIV-070). Self-link отвергать до RPC. Timeout/failure
  не становится разрешением; source graph limit не заменять новым алгоритмом.
- Native general create — exact unqualified sp_MakeDocsLink, три original
  inputs (parent/child Int,field Int DBNull), no Size/audit overrides/no outer
  transaction/retry. Только сервер владеет graph/cardinality/rights/audit/autodate
  и своими transaction boundaries. Дополнительный ReturnValue observation
  не является procedure input или новым write: actual positive ID затем
  проверяется read-only под original authorised endpoint scopes.
- FieldId>0 не исполнять через desktop-native adapter: active source client
  этот маршрут не выполняет. Domain/read/simulator contract не вырезать;
  другой native field route потребует отдельного source assignment.
- Delete — одна original vwСвязиДокументовПорядок DELETE; order — original
  batch select current two orders → **один UPDATE только одного order column**.
  Source audit/trigger rules остаются server-owned. Current full endpoint/
  relation preflight — отдельные read-only observations, не CAS transaction.
  Individual write predicate может проверять captured relation fields, но не
  даёт атомарной авторизации общего read/write workflow.
- Normal write response: finite independent10s authorised receipt read, поздняя
  caller cancellation не теряет completed mutation. Later fault/lost response
  сообщает MayHaveCommitted, без fake rollback/automatic replay/history receipt.
  Delete receipt показывает exact vanished ID; swap оба actual changed IDs/orders;
  general create actual positive relation ID. Partial/invalid result не даёт undo.
- Existing whole-action link history сохраняется (DIV-078); swap остаётся
  одним source UPDATE и одной записью history, без новой outer transaction.
  Recreated link получает новый actual ID/audit. Propagated rights/autodate не
  компенсируются самостоятельно. No new persistent columns/DDL/schema checks.

## Проверка completed-B11 fix

Existing real SQL rollback tests: direct/reverse/indirect cycle, source return
после discarded cycle payload, same-timestamp endpoint change, actual add/read/
delete/swap/history. Новые regression tests: original params/omissions; no native
transaction API; no FieldId route; original check negative/invalid/missing return
never permission; mutation response loss/post-read failure no invented receipt.
Existing finite supervised document GUI — simulator flow, не native fault proof.
SQL2008R2 production runtime и full production graph performance остаются open.

Проверено05.10.2026: original native graph/create/delete/swap/history и fault
boundary regressions,48 PASS/0SKIP13s; full Release build0warnings/errors6.65s,
focused format/verify PASS. Supervised SQL-backed GUI завершён98.4s/actual exit0,
actual general link create/delete и restored stand metadata125/126. Это source/
stand evidence, не SQL2008R2/production parity или full-graph benchmark.
