# Merge58 — итог координатора, 13.10.2026

Пользователь: «Оба отписались. с запросами следующим этапом. Проверь изменения и сделай merge».

Решение: **MERGED / SCOPED_ACCEPTED**. Product merge `8b4dbf8b3941aa9e6937eeef05903457d4da4a65`, tree `6effe804fc802fc267eff23717a37b61201c0f12`, ветка `codex/docview-rewrite`.

Родители: integration `98b8436d8a3f5a028c1ac18bde0e4678754a8c37`, А `197dfd8e432bca3ea4501c138c0daca0e562e9fe`, Б `fc982f2386b757a33467f2888dc4b0f7593b7963`. Сохранена история обеих веток; force/reset/rebase не применялись.

## Проверка исходников и стыков

R58-01 закрыт в проверенном объёме: callback подтверждённого удаления подписи подключён к очереди и реальным WPF surfaces; сохранены hints при full coalescing/mixed invalidation, busy/inactive replay, собственные origins child/picker, dirty Cancel/defer и запрет повторной mutation.

R58-02 закрыт в проверенном объёме: регистрации standalone Browser/List живут до завершения собственных операций; routes находятся в действительных async producers; UI Loaded/busy=false не снимают активный SQL lease. Native parent определяется после Loaded. Точный B resource patch применён к обоим browser csproj.

R58-03 ранее закрыт scoped: URL builder/router согласованы; существующие GET/input/SignalR fixtures сохраняются. Новый отчёт Б не менял ранее принятую product-версию `6722a1f8c394a38494937ad2d526c72dccef6e4f`.

Трёхстороннее объединение tree entries относительно соответствующих merge bases: конфликтов нет. В merge вошли 178 изменённых/добавленных файлов, включая 131 в src/tests/tools. Все **127 entries** последнего A combined manifest совпали mode/blob с merge. Ещё четыре файла — ранее принятый helper `tools/validation/scanner-ui-57/`; новых непроверенных product расхождений нет. Protected host неизменён: `abf9a00dd0f61be53ee2f8530d805368d6b83e76`, проверка только Git metadata.

## Доказательства и границы

[A58 report](../agent-a-premerge-corrections-58-2026-10-13/report.md), source/helper А `ef63e9fee3411c400b300ded1f5f10758ac8dac5`, product А `d501e429b056f21614de4012a0362c23984444b0`, Б `6722a1f8c394a38494937ad2d526c72dccef6e4f`.

- TRX: **225/225 passed**, failed/error/timeout/skipped 0.
- Actual WPF proof: **91 checks passed**, ActiveCount=0, GlobalWait=null; actual main/child/picker и standalone MSHTML workflows.
- Browser proof: Passed=true, Failure=null, 61 записей evidence (39 именованных assertions плюс диагностические observations); отчёт агента обозначает это как 61/61. Проверены MSHTML owner/popup icons и native формы.
- WPF/image worker/LegacyHost/Chromium builds: PASS по отчёту и успешным supervisor runs.
- Три runs завершились нормально, без forced cleanup; process trees подтверждены, pipes drained, mutex returned.
- Combined tree GUI/tests: `a0f4a9c76dc62dbc8a8ae7fd3ef44b6caafebe85`; Browser product tree: `7af3589c4b964458df061331fb34eb663f127711`. SourceVersion исходного checkout не принимался за identity overlay snapshot.
- Координатор проверил исходники, manifest, TRX, JSON и cleanup receipts; Windows/.NET runtime повторно не запускал.

Это не полная production acceptance. Chromium runtime, реальный домен/SQL/production UNC, admission архивного dirty draft, standalone EmployeeProfile runtime, количественный scroll/zoom/ROI и hardware input не доказаны. Эти ограничения сохранены из отчёта, не переименованы в PASS. Факсы остаются вне работ.

## После merge

А: [узкая non-GUI проверка actual merge](../../tasks/agent-a-postmerge-58-nogui-2026-10-13.md) непосредственно в `codex/docview-rewrite`; без новой ветки и без повторения GUI/profiling. Б ожидает завершения этой проверки. Публикация заданий не запускает внешние процессы.

**PAGE-NAV-SQL-59 — следующий этап, сейчас DEFERRED_BY_USER.** Из пользовательского SQL trace подтверждены повторные полные signature snapshots и stamp-page reads при показе большой страницы. Не исправлять в merge58 и не считать закрытым. Raw trace и пользовательские идентификаторы в Git не переносятся. Будущий scope: отделение лёгкого чтения отображения от подготовки подписания, жизненный цикл метаданных/архивных копий, инвалидирование и устранение дублей; точные задания/ветки назначаются отдельно после postmerge.

SQL120 остаётся в общей точке, Managed default/cache OFF, base-only thumbnails, SingleInstance и PUB-COMPOSITION-01 сохраняются. Это Git merge, не публикация новой поставки.
