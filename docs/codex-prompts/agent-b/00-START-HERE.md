# Agent B — START HERE

Активное задание **B-UI-04 — доводка готовых каталогов, поиска и папок, примерно8 часов**.
Ветка `codex/agent-b-legacy-ui`.
[Полное задание](../../tasks/agent-b-completed-dialogs-8h.md) · [координация](../../tasks/desktop-night-coordination-2026-10-06.md) · [whitelist revision5](../../tasks/ui-parity-initial-whitelist.json).

Ожидание после B-UI-03 заменено этим назначением. Сделать весь доступный пакет без паузы после каждой формы: готовые search dialogs и их popup/menus, catalog list/status/footer, folder rules/access, остатки minimum/long/empty/error/disabled визуала. Исправлять реальные различия; не повторять уже принятые изменения ради нового diff.
Закреплён31 exact View.13 workspace/metadata Views и5 readiness-unconfirmed paths возвращены А — не менять. LegacyParityVisuals/CommandIcons immutable; optional новый helper только для31 своих Views. Команды/models/bindings/predicates/lifecycle/SQL не менять.
Сначала реализация, один scoped build/GUI цикл по затронутым рискам; не full2141 и не повтор прежних матриц.8 часов — ориентир, без тестовой занятости. Shared desktop/SQL через exclusive lease.
Итог docs/ui-parity/dialogs-final/handoff.md, pinned safe evidence и exact integration exclusions, ordinary push/remote verification. Историю/evidence B-UI-02/03 сохранить. Screenshots и bundles не входят в final integration/main tree. Coordinator files самостоятельно не менять.

## Уточнение общего стенда 07.10.2026

B-UI-04 и31 editable Views остаются текущим заданием; промежуточный review А не останавливает вашу реализацию. Перед следующим GUI/SQL запуском применить [уточнение lease](../../tasks/desktop-night-coordination-2026-10-06.md): preflight после любого acquire, включая normal/new mutex; actual own exits перед следующим case/release-success. Только свой wrapper tools/validation/ui-parity/**; не трогать чужие процессы или общий supervisor. [A05-R1](../../audits/agent-a-desktop-review-2026-10-07.md) найден в wrapper А, это не утверждение о дефекте вашего неопубликованного кода. Не повторять старые проверки ради этого docs-only обновления.
