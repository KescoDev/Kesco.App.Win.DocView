# B10 — original replication RPC (DIV-063)

Задание05.10.2026 до provider-кода. Прочитаны DocImageDALC.DocImageCopy
(525–548) и полный original sp_ИзображенияДокументов_Copy из SQL-снимка.

Enabled adapter обязан вызвать original unqualified procedure, exact Int
image/archive inputs, @Wait Int InputOutput с initial1, без outer transaction.
Процедура сама решает: copy/master, queue при размере>1000000 или после ожидания.
Клиент не присваивает0 вместо исходного1, не пишет replication/membership tables.
Read-only exact-origin preflight сохраняется до RPC; он не является atomic CAS.
Один вызов, без retry. AffectedRows=-1 допускается. После success прочитать
actual registered membership/queue; missing/contradictory result — uncertainty,
не вымышленный success и не повтор. Output Wait наблюдать только после success.
Failure/cancel после dispatch не доказывает rollback file/native effects.

Disabled capability по-прежнему выполняет **ноль** SQL/master calls. Stand не
исполняет native copy и не подставляет фиктивную master procedure. Симулятор
остаётся отдельным. Детерминированная metadata enumeration сама не разрешает
репликацию; сохранение original implicit native opening path требует отдельно
подтверждённых IP/local archive/native dependencies и ещё не завершено.

Проверка исправления: boundary fake проверяет exact directions/input1 и отсутствие
WriteAsync; output0→actual queue,1→actual membership, unknown observations/failure
не превращаются в success, disabled path no IO. Existing event workflow tests
проверяют no retry/cancellation/deadlines. Production/master и SQL2008R2 unverified.

Проверка05.10.2026:13 copy boundary/workflow tests PASS,0 SKIP,1s
(также входят в общий41-test regression). Это fake boundary, не native file EXEC;
disabled capability не делает SQL calls. Current Release compilation0 warnings/errors.
