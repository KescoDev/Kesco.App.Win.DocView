# A-DESKTOP-08-R1 — импорт готовых подписей

**C08-I2 CLOSED_SCOPED / C08-I1 PLANNED / AWAITING_REVIEW.** Работа выполнена в
`codex/agent-a-desktop-integration-2026-10-10` по coordinator commit
`14d39a7edd469b14d9926da37ebcd392bd94ca3f`. Приёмка координатора и merge ещё впереди.

Product: **98855b6f785cc7320e4622f2f8b477110114d053**, tree
**d3dc81209b59adccb8e738786b331e153b6af799**. Два affected файла: существующий
`UiTextCatalog.cs` и адресный `FaxCaptionImportTests.cs`. Отчёт прежнего пакета08
(`ac1acd247854fa75be8f740339f79db654916c59`, product `3ad7ba0`) сохранён.

## Импорт и конфликт

[Входная таблица](../../tasks/inputs/fax-recipient-captions-from-b-08.json) содержит
20 RU→EN/ET ключей и семантически точно совпадает с
[pinned handoff Б](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/ec2b2b692b17eb6874eb5147fa9c0d4bbd3a5376/docs/handoffs/agent-b-native-contracts-fax/fax-recipient-captions.json):
сравнены количество, все точные ключи и обе строки каждого ключа.

Добавлены 17 отсутствовавших ключей в существующий UiTextCatalog. Новый движок
или runtime-загрузка входного JSON не создавались. Повторные ключи не добавлялись:

| Ключ | Существующие EN / ET | Входные EN / ET | Решение |
| --- | --- | --- | --- |
| Назад | Back / Tagasi | Previous / Tagasi | Сохранён Back / Tagasi; единственный конфликт EN |
| Отмена | Cancel / Tühista | Cancel / Tühista | Существующая запись сохранена |
| Лицо | Person / Isik | Person / Isik | Существующий compiled legacy resource сохранён |

Сохранение Back следует прямому требованию задания не ухудшать существующие точные
ключи; глобальное изменение других окон ради факсового Previous не выполнялось.
Проверено отсутствие дубликатов всех206 точных ключей primary Captions.

## Проверки

- Release affected WPF build: **0 warnings, 0 errors**. Published workers не собирались.
- **34 разных теста passed, 0 failed, 0 skipped**:20 новых строк таблицы ×3 literal
  RU/EN/ET assertions (60 сравнений с ожидаемыми строками) и14 существующих
  OperatorLanguageTests. Сравнений Translate с самим Translate нет.
- При компиляции тестового проекта прежние2 CA1416 и3 xUnit2031; новых предупреждений нет.
- Focused `dotnet format whitespace` и `--verify-no-changes` выполнены только для
  нового тестового файла. Каталог проверен `git diff --check`; посторонних formatting edits нет.
- Проверки не подключались к SQL, DS_buh, домену, физическим устройствам или внешним
  endpoints. GUI/full suite/benchmark не запускались: новые окна Б здесь отсутствуют,
  их actual RU/EN/ET runtime-проверка нужна после merge.

Собранный Core DLL и его копия в test output имеют одинаковый SHA256:
`003C606DA6C9992C804AA8D9FAFD8EBAC9DE4BB9215EA1116B4062C2A20D0B9B`. WPF build SHA256:
`CEDA9D253374A22071DBA9F1838F391DE071B443DC355503174D5404FC9E141D`. Проверки выполнены на точно закоммиченных affected исходниках;
после них product правок нет.

Три конечных own invocation (format180s, build300s, tests300s) завершились нормально:
whole tree / retained identities / pipes drained, **0 forced cleanup**, все unique
Local mutex освобождены, shared admission отсутствует. Наблюдалось9/24/17 своих
процессов соответственно; чужие процессы не очищались. Private receipts/TRX/output
оставлены в TEMP, имена и SHA256 перечислены в [report.json](report.json), raw output
в Git не включён. Финальный тестовый filter:
`FullyQualifiedName~FaxCaptionImportTests|FullyQualifiedName~OperatorLanguageTests`.

## План и оставшиеся gates

[C08-I1 wiring plan](../../handoffs/agent-a-desktop-integration/fax-recipient-wiring-plan.md)
готов: borrowed diagnosed DS_person, optional DS_user resolver только с подтверждённым
local/RDP client name, оба Program entry paths, captured язык/actor, cancellation и drain.
Готовый подтверждённый RDP client-name API в просмотренном startup/DataAccess коде
не найден; SQL wsid не принимается за этот API. До доказанного seam optional resolver
остаётся null. Program/source Б сейчас не менялись и не импортировались; sendPorts/native
dialing остаются отключены, simulator в production не добавлен.

C08-R1 исправляет Б; UI freeze/revision защита А сохранена. C08-I1 — отдельная
функциональная интеграция после exact merge и узкой merge-проверки, затем actual
main→fax→recipient/доступность/языки/закрытие. ADR0007 ordinary/printed previous/remainder
остаётся DECISION_REQUIRED. HTML renderer, реальные report/device/fax/EWS endpoints,
обычный доменный оператор, SQL2008R2 и новая публикация сохраняют прежние отдельные
USER_DEFERRED/decision gates. Полная production/B20 приёмка не заявляется.

Protected/local/untracked/experiments, legacy/submodules, shared AGENTS/state/CSV/DIV,
SQL patterns, independent registry-first DS, cache OFF/schema OFF сохранены.

