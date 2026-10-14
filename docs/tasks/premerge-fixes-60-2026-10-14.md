# Premerge60 — закрыть блоки перед объединением

14.10.2026, review по запросу пользователя16:41 МСК. Приоритет над текущими checkpoint/wait. [Review](../audits/premerge-review-60-2026-10-14/coordinator-review.md). Обе ветки60 прежние.

## А — ACTIVE R60-I01: завершить применение и проверку
Базовый ваш HEAD80210635; не переимпортировать старые host files. В B84dcf00c прочитать docs/handoffs/agent-b-60/menu-consumer-completion.md и archive-metadata.md.
1. В свою ветку применить A-owned artifacts: MenuConsumerHosts60.cs → MainWindow/MainWindow.MenuConsumers60.cs; secondary-menu-consumers.patch; typed-form-composition.patch; typed-form-shutdown.patch; end-work-host.patch. Исходные три ранних handoff уже применены, повторять не нужно. Согласовать новые final pins Б перед итоговой проверкой.
2. Включить page-count-display-A80210635.patch и ArchiveMetadataDisplay60Tests.cs → tests/DocView.Tests. Старый page-count-display.patch не применять поверх новых вращений. Сохранить canonical thumbnail rotation, individual offsets, base-only, prepared session cancellation59 и0 SQL при navigation/focus/rotation. DB metadata не исправлять, dialog не добавлять, private import/edit integrity оставить строгим.
3. B-owned product files использовать только в отдельном combined checkout для сборки/проверки; не коммитить их в А. Опубликовать собственный applied commit, точную карту artifacts и pinned combined source. Не считать docs patch применённым product change.
4. После B R60-B04 и финального clipboard67ff6649 — одна актуальная combined Native WPF build + meaningful focused tests. Включить metadata меньше/больше файла, обе navigation/thumbnail bounds, неизменные DB metadata и reader counters; scanner rotation/cancellation affected regressions.
5. Завершить ранее назначенную actual row/right-click/keyboard проверку combined source: 0/1/multi, Ctrl/Shift, F2/Ctrl+F2/F6/Ctrl+W, text input clipboard, отсутствие двойного выполнения, stale target после await, scanner description guard. Проверять маршрутизацию событий, а не только private adapter calls. Legacy/Light/Dark по affected routes, без Full/soak. Stand последовательно, finite deadlines и own-process supervisor.
6. Краткие JSON receipts ключевых checks/errors/exit в audit (без private данных), product/helper/combined pins. Остальную неполную parity сохранить в реестре; не расширять исправление блоков новым redesign. Если конкретный missing host мешает safety/действующей операции — явно назвать. Затем ожидать review.

## Б — ACTIVE R60-B04: mail stub не должен ломать просмотр
Ветка codex/agent-b-60-2026-10-14. Не переписывать A hosts.
1. Воспроизвести текущий source error path тестом с IPageCountMismatchOutbox, который выбрасывает IOException/UnauthorizedAccessException: реальный worker уже возвращает корректный frame при несовпадении metadata, но RenderAsync падает на уведомлении. Зафиксировать before.
2. Обработать ожидаемые ошибки записи уведомления отдельно от decode/display. Frame должен вернуться с фактическим PageCount, thumbnail/navigation после admission должны работать. Ошибку записи логировать; не писать queued/sent/suppressed success при failure. Не глотать cancellation и не отключать strict private-source checks.
3. Не вводить бесконечный retry/background queue, SQL writes или SMTP. Сохранить20-minute suppression для успешной durable admission, возможность повторить после failure и явный PendingConnector. Не считать уведомление доставленным. Решение о повторе сделать ограниченным, без файлового log storm на каждой миниатюре.
4. Проверить cancellation, failed persistence→recovery, unchanged metadata и успешную запись/дедупликацию. Передать А окончательный pin и результаты; обновить combined manifest после новых исходников либо явно пометить старый как historical. Clipboard67ff6649 не потерять.
5. Оставшиеся B menu parity пункты выполнять по действующему заданию независимо; не возвращаться к гипотезе SignalR без новых симптомов. По завершении блокирующего исправления сразу опубликовать готовый handoff А, не ждать полного второстепенного backlog.

## Границы
Ownership60 прежний; расширение metadata display — только А, renderer/outbox/Wang/typed consumers — Б, согласно уже опубликованным handoffs. Факсы paused. Protected host не читать/менять/хешировать (контроль только Git metadata).
Central SQL120,0 SQL page/focus/rotation, base-only thumbnails, cacheOFF, local panel cursor, SingleInstance/X→minimize сохранить. Schema/column checks запрещены. Runtime/host packaging profile не менять, дистрибутив сейчас не публиковать. No reset/clean/force; сохранить local experiments.
Обычные commits/push только в своей ветке. Product merge в integration пока запрещён агентам. Эта публикация не запускает внешние процессы. Координатор выполнит merge после проверки закрытия блоков.
