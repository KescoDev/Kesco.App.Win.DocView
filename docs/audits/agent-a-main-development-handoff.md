# A-DEV-01 — текущая разработка (не финальная приёмка)

Ветка `codex/agent-a-development`, coordination baseline `b2932ba0212052392787758ba763191a73214175`.
Основная логика и новые окна subset/remainder/copy реализованы; portable matrix 19/19.
Первый запуск 15/19: четыре тестовые подготовки не задавали обязательное лицо для NewDocument;
исправлен тестовый fixture, production validation не ослаблялась. TRX сохранены в приватном TEMP.

Следующий шаг — последовательный supervised GUI в сеансе Nick 10, затем общий Release suite.
На 06.10.2026 проверена ветка Б: только coordination baseline, published GUI reservation отсутствует.
Обнаруженный чужой DocView PID 22212 относится к сеансу 11: не активируется, не закрывается,
не используется сценарием. Все GUI операции ограничены PID/HWND собственного запуска в сеансе 10.
SQL/schema/import в GUI не используются. При обнаружении активного чужого окна в сеансе 10
прогон откладывается. Сценарии local/UNC будут выполняться последовательно.

Новые формы ещё **не переданы для визуального batch**. B13 остаётся InProgress;
native Save-to-original, SQL 2008 R2 production runtime и B14 gates закрыты.
Подробности: [feature assignment](../features/agent-a-b13-subset-desktop-assignment.md).
