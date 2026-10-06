# A-DEV-01 — текущая разработка (не финальная приёмка)

Ветка `codex/agent-a-development`, coordination baseline `b2932ba0212052392787758ba763191a73214175`.
Основная логика и новые окна subset/remainder/copy реализованы; targeted matrix 27/27
(24 portable + 3 actual-worker), zero failure/skip, 81 секунд.
Предварительные GUI Save/Copy и окончательные focused UnknownFirst/UnknownSecond
прошли со штатным выходом. Проверенная передача неизвестного первого результата
на durable stage разрешает readonly reopen без повторной публикации.
Итоговая
матрица 14 local/UNC сценариев и полный unfiltered suite ещё впереди.
Первый запуск 15/19: четыре тестовые подготовки не задавали обязательное лицо для NewDocument;
исправлен тестовый fixture, production validation не ослаблялась. TRX сохранены в приватном TEMP.

Следующий шаг — последовательный supervised GUI в сеансе Nick 10, затем общий Release suite.
В текущем batch сеанс 10 используется только для этой последовательной матрицы;
параллельный GUI/SQL запуск в нём не планируется. После матрицы будет опубликован
финальный handoff и статус освобождения стенда.
На 06.10.2026 проверена ветка Б `af57234`: прочитан опубликованный
`docs/ui-parity/handoff.md`; перенос её изменений в ветку А не выполнялся.
Обнаруженный чужой DocView PID 22212 относится к сеансу 11: не активируется, не закрывается,
не используется сценарием. Все GUI операции ограничены PID/HWND собственного запуска в сеансе 10.
SQL/schema/import в GUI не используются. При обнаружении активного чужого окна в сеансе 10
прогон откладывается. Сценарии local/UNC будут выполняться последовательно.

Новые формы ещё **не переданы для визуального batch**. B13 остаётся InProgress;
native Save-to-original, SQL 2008 R2 production runtime и B14 gates закрыты.
Подробности: [feature assignment](../features/agent-a-b13-subset-desktop-assignment.md).
