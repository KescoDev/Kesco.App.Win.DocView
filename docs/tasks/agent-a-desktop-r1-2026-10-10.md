# A-DESKTOP-08-R1 — закрыть переданный стык локализации

**ACTIVE**, только codex/agent-a-desktop-integration-2026-10-10. Продолжить собственный product 3ad7ba0b04369a6c948814b2b443cabecfc2754e / report ac1acd247854fa75be8f740339f79db654916c59. Общий большой пакет повторно не выполнять.

Основание: [проверка координатора](../audits/parallel-08-review-2026-10-10/coordinator-review.md), C08-I2. Импортировать [зафиксированные входные переводы](inputs/fax-recipient-captions-from-b-08.json) из handoff Б на ec2b2b692b17eb6874eb5147fa9c0d4bbd3a5376 в единственный существующий UiTextCatalog. Существующие точные ключи не дублировать и не ухудшать; проверить конфликты значений. Не менять Б-owned FaxWindow/FaxRecipientWindow/модели и shared SQL. Не создавать другой localization engine.

Проверка: достаточный affected build и адресная проверка RU/EN/ET ключей с ожидаемыми EN/ET строками, без сравнений Translate с самим Translate. Новый полный GUI/full suite не нужен для импорта таблицы. Actual new B windows станут доступны после merge — не объявлять их проверенными в своей ветке.

C08-I1: оформить краткий план последующего Program wiring по [прикреплённому pinned handoff](https://github.com/KescoDev/Kesco.App.Win.DocView/blob/ec2b2b692b17eb6874eb5147fa9c0d4bbd3a5376/docs/handoffs/agent-b-native-contracts-fax/integration.md), включая existing diagnosed DS_person/optional DS_user, правильный RDP client name, отсутствие sendPorts/native dialing и lifetime. Сейчас не импортировать исходники Б и не писать код с зависимостью от отсутствующих типов. C08-R1 исправляет Б в неизменяемом вами backend; защиту UI сохранить.

Отчёт: docs/audits/agent-a-desktop-r1-2026-10-10/report.md и report.json, exact product SHA/tree, affected checks, прежние gates, C08-I2 закрыт scoped/C08-I1 planned. Прежний report08 не заменять. Ordinary commit/push своей ветки; после финального отчёта остановиться для review.

Владение32, protected/local/untracked/experiments, cache OFF/schema OFF, independent DS, common SQL diagnostic policy, no force/reset/clean/rebase, no legacy/submodule/main/integration edits сохраняются. Реальные устройства/домен/публикация не разрешены. Это точечное исправление, не новый восьмичасовой цикл.
