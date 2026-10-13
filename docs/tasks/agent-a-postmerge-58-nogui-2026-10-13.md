# А — проверка merge58 без GUI

Рабочая ветка: **codex/docview-rewrite**, без новой ветки. Merge `8b4dbf8b3941aa9e6937eeef05903457d4da4a65`, tree `6effe804fc802fc267eff23717a37b61201c0f12`. [Review](../audits/merge-58-2026-10-13/coordinator-review.md).

1. Сохранить локальную/untracked работу; получить integration обычным безопасным способом, не reset/clean/rebase. Зафиксировать проверяемый commit/tree.
2. Проверить фактический объединённый исходный состав и оба browser resource entries. Выполнить targeted Release build WPF/обоих browser hosts, Managed default. Уже принятые 225 tests/91 WPF/native proofs переиспользовать при совпадении файлов; повторять тесты только при конкретном отличии или обнаруженной проблеме.
3. GUI/Full/soak/profiling не запускать. Production SQL writes, registry/deployment, факсы и protected host не трогать. Protected host — только Git metadata. User SQL issue PAGE-NAV-SQL-59 не исправлять в этом задании.
4. При фактическом integration defect вне protected файла разрешены минимальные исправления обычными commits непосредственно в integration и целевая проверка. Не расширять scope на новые функции/SQL оптимизацию.
5. Опубликовать `docs/audits/agent-a-postmerge-58-2026-10-13/report.md` и `report.json`: exact SHA/tree, build commands/outcomes, использованные прежние evidence, исправления/остаточные ограничения. После отчёта ждать координатора.

Б ждёт итоговую проверку А. Старые ветки57 больше не используются для новой product работы. SQL-оптимизация — следующий отдельно назначаемый этап. Публикация этого задания не запускает процесс агента.
