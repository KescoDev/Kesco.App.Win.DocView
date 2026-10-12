# DB-SQL-TIMEOUT-120 — общий timeout SQL-команд
Решение пользователя: **12.10.2026 18:01 МСК**. Обязательное требование ко всем существующим и новым DB execution paths DocView.

## Контракт
- Значение по умолчанию **CommandTimeout = 120 секунд** для выполнения SQL: SELECT/reader/scalar, INSERT/UPDATE/DELETE/nonquery, вызовы хранимых процедур (CommandType.StoredProcedure), произвольный SQL-текст и многооператорные batches (CommandType.Text), в том числе внутри транзакций и фоновых операций.
- Установить default централизованно в DataAccess/executor/configuration, с явным применением к реальному DbCommand/SqlCommand и Dapper CommandDefinition/commandTimeout. Не оставлять часть путей на неявном provider default30s; не размазывать magic120 по UI.
- Это **timeout выполнения команды**, не только Connection Timeout/Connect Timeout строки подключения. Один Connect Timeout=120 не выполняет требование. Таймаут установления соединения — отдельный параметр; этим решением его значение не меняется.
- 120 секунд — default, не искусственная задержка и не запрет ранней пользовательской отмены. Сохранить CancellationToken, cancel при смене контекста/закрытии, finite teardown и обработку ошибок. Значение0/infinite не использовать как default. Существующий явный override применять только с понятным назначением и отражать в диагностике; случайные локальные30s не считать осмысленным override.
- Проверить внешние CancelAfter/deadline в Application/Core: прежние общие20/30s не должны автоматически обрывать штатный SQL раньше нового default. У SQL должна оставаться возможность использовать полный командный бюджет после открытия соединения. Простая установка outer deadline120 с запуском до connection/queue не гарантирует этого; согласовать бюджеты по фазам.
- Не менять попутно несвязанные browser load/worker decode/IPC deadlines. Не снимать ограничения целиком и не делать blanket replace всех30→120.
- При timeout сохранять outcome отдельно от caller cancellation, реальную длительность, OperationId/CommandId и фактически применённый CommandTimeoutSeconds. DB wait cursor удерживается до фактического завершения/освобождения ресурсов и возвращается в исходное состояние. Timeout write-команды не запускает автоматический retry и не означает доказанное отсутствие серверных эффектов.

## Назначение и владение
**Б** реализует B52-SQL120 дополнительно к B52 в codex/agent-b-found-tiff-2026-10-12: узкое изменение центрального DataAccess/executor/default options и соответствующих tests, inventory всех provider/Dapper entry points и внешних DB budgets. Это расширение ownership на эти файлы только по timeout policy; SQL-текст, схема, права, connection strings/secrets, business effects не меняются.
**А** соблюдает новое правило в своих DB-backed маршрутах; для действительно A-owned external deadline Б передаёт exact path/hunk/обоснование, А применяет и проверяет в своей ветке. В B-owned уже переданных Application/thumbnail/session files Б правит непосредственно. Не править один файл параллельно и не импортировать moving branches.
Frozen DatabaseActivity/DatabaseWaitCursor API из revision52 сохраняется: увеличение SQL timeout не требует менять shared cursor implementation или pinned dependency. Нужные новые scalar log fields по прежнему narrow B scope.
Б готовит совместимый default, не вводит обязательный новый API, который сам по себе ломает независимую A-сборку. Известные внешние20/30s должны быть перечислены и исправлены/явно классифицированы; неприменённый hunk остаётся INTEGRATION_PENDING, не PASS.

## Проверка и сдача
- Подтвердить фактический120 на command boundary для text/query/scalar/nonquery/reader/stored procedure/transaction и всех применяемых executor entry points, включая Dapper.
- Проверить default, допустимый явный override, timeout и раннюю пользовательскую отмену; reader/transaction/connection cleanup и wait cursor при error/cancel.
- Проверить согласованность outer budgets: виртуальные/контролируемые задержки не должны прерывать default SQL на старых20/30s. При доступном read-only стенде одна ограниченная representative операция дольше30s, но короче120s; не проводить нагрузочный тест и не делать mutations ради ожидания.
- Тесты/конфигурационный обзор отделять от реального SQL evidence. Не требовать многократного ожидания120s для каждой unit проверки.
- В B52 report добавить **B52-SQL120**: central default source, покрытие entry points, список внешних deadlines/исключений, actual applied timeout log, tests и pending A handoffs. А отражает применённые изменения своих маршрутов в A52 report.
Остальные ограничения52 сохранены. Публикация этого требования — документация и назначение, а не уже изменённая сборка.
