# UI59 и резерв SQL59 — разделение 13.10.2026

Общая база обеих новых веток: **`5ee360ab437feb4842ca4142fa72fcf9b26d2619`**, актуальный integration после merge58 и последующих изменений публикации. Эти изменения сохраняются; новый stage не откатывает сборку/профиль поставки.

- **А**: `codex/agent-a-sql-59-2026-10-13`, [ожидание задания](agent-a-sql-59-awaiting-2026-10-13.md). Пользователь даст SQL scope позже; сейчас никаких SQL/product изменений не назначено.
- **Б**: `codex/agent-b-ui-forms-59-2026-10-13`, [семь UI/form задач](agent-b-ui-forms-59-2026-10-13.md), ACTIVE. [Log triage](../audits/ui-regressions-59-2026-10-13/log-triage.md).

Это указание заменяет старое распределение57/58: UI/composition/scanner/grid/nav/forms принадлежат Б в B59. А не правит эти физические файлы. При последующем SQL задании coordinator явно разделит общие read contracts и preview/session files, при необходимости через exact handoff, без параллельного редактирования одного файла.

Работа ведётся в новых ветках, обычные commit/push только своего scope. Прежнее разрешение А править integration для postmerge58 прекращено этим новым этапом. Сохранить локальные/untracked изменения, не переносить незавершённый product молча. Непредставленный отдельный postmerge58 report не объявляется выполненным: его прежний статус сохраняется как исторически не подтверждённый; новая задача пользователя не блокируется им.

Не выполнять merge/rebase/main/force/reset/clean. Общие AGENTS/START/state — координатор. Факсы/protected/SQL120/SingleInstance/base-only thumbnails/PUB-COMPOSITION-01 сохраняются. Публикация веток/заданий не запускает внешние процессы.

Предыдущая просьба об одинаковых grid касается общего visual style; новые указания требуют правильных **файловых** legacy колонок и directory-only eager scanner tree с on-selection file reads. Это явное уточнение пользователя выше старых тестов57, требовавших archival fields и eager files.
