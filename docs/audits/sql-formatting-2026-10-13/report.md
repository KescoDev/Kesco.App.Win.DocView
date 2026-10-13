# SQL formatting — integration

Выполнено по прямому поручению пользователя в `codex/docview-rewrite`, база `5a6255c0`. Установлен Laan.Sql.Formatter 0.3.5 через PackageReference; Roslyn подключён в инструменте обслуживания исходников через assemblies используемого .NET SDK. ScriptDom 180.117.0 соответствует версии существующего SchemaGuard. [Настройки](../../../.sqlformat.json) копируются в output/publish и загружаются один раз из каталога приложения, без поиска в CWD/home. [Инструкция](../../../tools/DocView.SqlFormat/README.md).

Roslyn выделяет константные, составные и интерполированные C# SQL expressions. SQL распознаётся библиотечным парсером/токенизатором. Regex для этого не используется. Источники преобразованы в читаемые многострочные raw strings. Проверка round-trip сохраняет SQL-токены, соседство составных операторов, литералы, идентификаторы, комментарии, интерполяции и границы конкатенации. Laan применяется к поддерживаемому синтаксису; для остальных legacy batches используется раскладка исходных ScriptDom tokens без переписывания SQL. При невозможности гарантировать сохранность текста исходная команда сохраняется.

Форматирование включено в общий исполнитель **до отправки на SQL Server**: Dapper, в том числе после раскрытия IN/list parameters; ADO.NET text nonqueries; stamp scalar/transaction commands. SQL observations получают фактический bound CommandText. Profiler будет получать многострочный statement текстового batch/sp_executesql, а не только клиентский pretty log. StoredProcedure RPC names, значения/типы/directions параметров и определения процедур в БД не изменяются. Интерфейс Profiler и отображение RPC envelope управляются SQL Server/Profiler. Реальная сессия Profiler не запускалась; окончательный bound command и неизменность parameters проверены регрессией на SqlCommand.

Ограниченный кэш форматирования: до 256 entries / 524288 characters суммарно по keys/values; повторные команды не парсятся заново. Это только кэш форматирования, не результатов БД. SQL120, DatabaseAwareDeadline, transactions/receipts, schema OFF, Managed default, page/image caches и этап PAGE-NAV-SQL-59 не изменены. Functional fax scope не возобновлялся; изменения его SQL — только оформление, проверки используют fake adapters.

Финальные результаты:

| Проверка | Результат |
|---|---|
| Форматтер, SQL adapter/contract/budget/diagnostic/parameter regressions | **454 PASS**, failed 0, skipped 0 |
| WPF build, без публикации/GUI | **PASS** |
| Roslyn source formatting check | **683 SQL candidates**, changed files 0 |
| Финальная сверка с base `5a6255c0` | **184 изменённых файла PASS**; SQL token/interpolation signatures, прочие C# tokens product/tools сохранены |
| Более ранняя полная сверка tracked scope | **1906 файлов PASS** |
| Копирование .sqlformat.json в WPF output | **PASS** |

Старые SQL assertions, зависевшие от whitespace, переведены на token sequence/equality/prefix/suffix через ScriptDom; требования к правам, write targets/columns, порядку команд и параметрам сохранены. Проверка multiline SQL в JSON-логе теперь читает JSON property, а не ищет неэкранированный перевод строки в сериализованной строке.

Все окончательные supervised прогоны имеют deadline 300 s, normal exit, no forced cleanup, whole owned tree proven, pipes drained и возвращённый уникальный Local mutex. Чужие процессы не завершались. [Evidence](validation.json) фиксирует private TEMP paths и supervisor results. Ранние FAIL отражали whitespace-dependent assertions и были исправлены; итоговые counts взяты только из окончательного запуска.

Inventory: Git-tracked C#/SQL files под src/tests/tools. Protected DocumentEditingHostService.cs исключён до чтения; user untracked files, включая корневой одноимённый файл и tools/validation/merge-only-09, сохранены. Legacy не менялся. PowerShell/VBS строки и хранимые определения на сервере в массовое переписывание не включались. Сохраняются намеренные whitespace boundaries у SQL fragments; diff whitespace warnings для таких raw strings не означают потерю разделителей или изменение SQL.

Поставка, GUI, production SQL writes и реальная Profiler trace не выполнялись. Этот отчёт не закрывает внешние production/domain gates предыдущего этапа.
