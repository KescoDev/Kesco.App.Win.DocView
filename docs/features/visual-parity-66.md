# Visual parity: Legacy components and three pilots

30.10.2026. А66 ACTIVE в `codex/docview-rewrite`. Актуальное поручение —
`7d578a5d`, review `fbe95d80` (remote `d91da85d`), acknowledgement `81e33cd2`.
Product layout checkpoint `7650d6c3`, GUI follow-ups `ff9b6f2a`/`b622deb4`.
F01 source7df347e1 исправляет также воспроизведённую зависимость от истории scrollbar; финальные keyboard/матрица/evidence ещё в работе.

GUI А65 остаётся **DEFERRED_BY_USER**, не PASS. Его IDs/receipts/pins сохранены;
возврат требует отдельного назначения. **Полная visual acceptance А66 не получена.**

Цель — воспроизведение legacy, включая размеры, шрифты, подписи, иконки,
состояния и поведение. Сходство «на глаз» и functional PASS этого не заменяют.
Порядок: Поиск → Сохранение в архив → общая Email/Disk. Общие компоненты
меняются после установления повторяющегося runtime-контракта, без нового дизайна
или массовой правки остальных форм до review пилотов.

## Текущий статус и доказательства

Авторитетная сводка — [current-status.json](../audits/agent-a-visual-parity-66-2026-10-25/current-status.json).
В ней у каждого свежего GUI/native case сохранены фактически исполненные
product/helper hashes. Один новый SHA не переносится автоматически на старые
снимки или тесты. [Матрица состояний](../audits/agent-a-visual-parity-66-2026-10-25/pilot-state-matrix.json)
разделяет фактические проверки и остающиеся оси.

- **C01:** код и 9 headless adapter checks ранее приняты. В показанной SoftwareOnly
  WPF fixture подтверждены Person1 Apply/Cancel и Enter на этих кнопках, IDs/history,
  закрытие ребёнка и возврат фокуса. Tab/Shift+Tab/Escape наблюдались отдельно;
  legacy FindAll — browser chooser, его keyboard parity требует runtime-эталона.
- **C02:** реальные меню страницы/миниатюр, Span2–3/List2,3 и Apply selected/all
  проверены в диагностическом scope, соседняя строка и независимые graph fields
  сохранены. 120+120 — posthoc assertions двух GUI cases, не240 unit tests;
  один physical OK не доказывает внутреннее число dispatch.
- **C03/F02:** click Accept/reset, Cancel и multiline Enter проверены scoped.
  Enter на OK/Escape подтверждены names/neighbor/focus; дополнительное окно
  классифицировано native+UIA как штатный thumbnail ToolTip. Owner-close
  отбрасывает незавершённый draft и естественно освобождает owned job.
  Legacy browser chooser keyboard parity остаётся отдельной проверкой.
- **C04/F01:** Source7df347e1 устраняет высотное обнуление на173–200 DIP и
  воспроизведённую зависимость от истории scrollbar. Одинаковый final522×329
  теперь даёт viewport120 при прямом/обратном переходах. Loaded/placeholders,
  оба splitter, hide/show, images/tabs и обычный zoom100 проверены scoped.
  Native toolbar overflow keyboard/dropdown ещё проверяется; full100/150
  paired legacy/new и ordinary Main не объявлены завершёнными.
- **Search summary:** source formatter исправлен в6c94d37e; старый статус
  FIX_PENDING неактуален. Сопоставимая полная visual acceptance остаётся OPEN.

[Доступный evidence index](../audits/agent-a-visual-parity-66-2026-10-25/completion-evidence-index.json)
содержит компактные обезличенные JSON/PNG с фактическими pins. Недостающий hash
старого driver обозначен NOT_CAPTURED, не заменён текущим. Full ordinary Main,
default renderer, matching legacy/new geometry/pixel и physical100/150 matrix
пока OPEN; диагностический SoftwareOnly их не закрывает.

[Native local pipeline proof](../audits/agent-a-visual-parity-66-2026-10-25/native-local-pipeline-2026-10-28/proof.json)
закреплён на `e2207dfc`: Rapid/Edited выполнили по одному prepare/seal/save/publish
на собственном локальном fixture, результат реально открыт как TIFF с 3 страницами.
У edited проверены 18432 pixels независимым WIC decoder; исходные bytes сохранены,
owners освобождены, owned jobs завершились. Это локальная поставка файла;
archive SQL, ordinary Main и полная visual acceptance остаются вне этого proof.
Предыдущие 93 Native regression tests сохранены как доказательство своего
product scope. После C01…03 root получил 101 PASS; эти тесты и 9 headless adapter
cases отделены от фактических GUI/visual gates.

## Воспроизводимые и исторические материалы

- [Задание и критерии](../tasks/agent-a-visual-parity-66-2026-10-25.md).
- [Coordinator review C01…04](../audits/agent-a-visual-parity-66-2026-10-25/coordinator-review-2026-10-28.md).
- [Подтверждение начала](../audits/agent-a-visual-parity-66-2026-10-25/acknowledgement.md).
- [Tooling и команды](../audits/agent-a-visual-parity-66-2026-10-25/tooling.md).
- [Карта legacy/WPF](../audits/agent-a-visual-parity-66-2026-10-25/form-map.md).
- [Реестр форм](../audits/agent-a-visual-parity-66-2026-10-25/form-registry.json).
- [Матрица состояний](../audits/agent-a-visual-parity-66-2026-10-25/pilot-state-matrix.json).
- [Историческая сводка 26.10](../audits/agent-a-visual-parity-66-2026-10-25/progress-2026-10-26.json)
  теперь явно указывает на текущую сводку и сохраняет прежние receipt values.

Source passports сохраняют источник и hash, но не выдумывают inherited font,
runtime position, resource fallback или DPI. Semantic mapping подтверждается
по реальным элементам; технические UIA деревья не сравниваются один к одному.
Original legacy source и закрытые пользовательские файлы не помещаются в новый
инструмент и не переписываются ради удобного эталона.

## Текущие границы

Старые GetCursorPos/RDP blocks и reported scale 200 относятся к датированным
попыткам. Они не являются текущим глобальным запретом GUI: свежие capture receipts
существуют. Исторические 100/150 smoke/repeat/control-shift и ранние captures также
сохраняются со своими pins; они не заменяют матрицу последнего продукта.

Остаются актуальный physical 150 и minimum/ordinary/wide matrix, paired overlay /
per-control geometry/pixel classification, показанные child/keyboard/focus cases
и обычный Main entry каждого пилота. Исторический Search 150 имел 842×672 против
legacy 941×688; нельзя исправлять это ресэмплингом или объявлять текущим PASS.

Genuine legacy Email по-прежнему требует проверенного LDAP/Autodiscover/EWS
test identity и startup contract. Синтетический WPF sender его не подменяет.
Legacy Disk populated helper сохранён compile-only в trace-and-fail-first scope;
пока не разрешено ни одного codec exception и populated baseline не заявлен.
Legacy Archive v7 Filled завершился отказом 78: отсутствовавший ShowPersonUrl
вызвал NullReference в PersonURL getter. Root добавил публичную example.invalid
link-format dependency и собрал v8; она ещё не запускалась и ждёт review.
Filled baseline не принят. Отдельно reviewed own-stand startup effects и
state-specific receipts сохраняются; их нельзя обозначать общим zero-SQL утверждением.

Protected host, Native/cacheOFF/RAM lifetime/SQL0+120, SingleInstance/focus/tray и
paused факсы сохраняются. Снимки и инструмент остаются dev/test evidence, не
дистрибутив. Ни SQL production writes, ни реальные письма/печать/сканирование этим
этапом не разрешены.

Baseline pixels не перерисовываются и не масштабируются; допуски не расширяются
ради скрытия конкретного дефекта. Полная equivalence восстановленного legacy
source и исходного бинарника остаётся UNKNOWN. Текущие доказательства и открытые
gates перечислены в current-status и state matrix, а не в историческом pointer.

Свежие реальные снимки с явно указанным QA SoftwareOnly renderer: [capture review](../audits/agent-a-visual-parity-66-2026-10-25/software-fixture-captures-2026-10-28/review.json). Это рабочая диагностика текущего белого default-renderer client, не приёмка ordinary entry или150%. Итоговый regression —133/133, actual adapter races —9/9; полная visual matrix остаётся OPEN.
