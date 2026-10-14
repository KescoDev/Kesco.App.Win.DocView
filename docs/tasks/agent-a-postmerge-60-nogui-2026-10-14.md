# Дополнение14.10.2026 19:26 МСК

После завершения этой проверки перейти к [А61: меню просмотра Ctrl+W](agent-a-ctrlw-document-menu-61-2026-10-14.md) в той же codex/docview-rewrite без новой ветки. Если postmerge уже завершён, не повторять его целиком. Ограничение ниже на новые возможности относится к самой проверке merge и не запрещает отдельно порученную А61. Её UI-проверки имеют собственный узкий объём.

---

# А — POSTMERGE60-NOGUI

14.10.2026. Проверить фактическое объединение **50c8f32eb3f02740fd223ef0f2294ab8c14e2ba6**, product tree **925f24c0dc93a8b78f9e98ec29ff6988c7be67e0**, затем актуальный docs HEAD в **codex/docview-rewrite**. Новую ветку не создавать. Исторические A60 menu tasks в старой ветке прекращены. Б WAIT_POSTMERGE60.

1. Сохранить local/untracked/experiments, проверить status и безопасно перейти в integration. Без reset/clean/force. Убедиться, что merge имеет родителей integration51dbfe6e, A185e8fdf, B1ee46d89; свои handoffs/metadata display/110x110/Shift anchor и B clipboard/mail исправления присутствуют.
2. Native Release сборка фактического merge. Целевые регрессии прежнего combined140+14 и B mail46 — выполнить нужный объединённый набор без бессмысленного повторения одинаковых tests. Особое внимание позднему B1ee46d89: registry fallback/explicit settings precedence, fake SMTP success/failure/cancellation/owned default outbox drain; R60-B04 failed storage→frame/recovery; metadata меньше/больше, thumbnail/navigation bounds, zero additional reader calls, canonical page rotation/shared cancellation59,110x110 и1000-page bounded retention.
3. **Без GUI/Full/soak и без реального SMTP/production SQL.** Не запускать обычный DocView с registry SMTP ради проверки, не создавать реальные сообщения и не менять реестр. Использовать существующие fake/injected transports/isolated fixture configuration. Если тесту нужны live settings/network, оставить конкретный gate OPEN. Сборка/worker unit tests не означают разрешение живых отправок.
4. Исправлять только обнаруженные integration regressions, минимально. Для этого обычные commits/push непосредственно в codex/docview-rewrite разрешены. Не возобновлять menu backlog/факсы/новые возможности. Если потребуется B-owned producer fix, согласовать exact patch, исключить параллельное редактирование.
5. В docs/audits/postmerge60-2026-10-14/report.md и report.json: exact tested HEAD/product/helper, команды, passed/failed/skipped, ограничения, собственные fixes/коммиты, нормальный выход/cleanup своих процессов. Итоговый обычный push и ожидание координатора. Не публиковать дистрибутив.
6. Native Debug zlibstatic.lib остаётся отдельным известным ограничением; не тратить этап на широкую перенастройку toolchain, если required Release проходит. Остатки legacy parity и production gates сохранить в реестре, не объявлять закрытыми.

Protected DocumentEditingHostService.cs не читать/менять/хешировать, metadata blob abf9a00dd0f61be53ee2f8530d805368d6b83e76. Факсы paused; SQL120/0page/focus/rotation, base-only, cacheOFF default, panel cursor, SingleInstance/X→minimize, user logging policy и текущий publication profile сохранить. Schema/column checks запрещены.
