# Visual parity: Legacy components and three pilots

28.10.2026. А66 ACTIVE в `codex/docview-rewrite`. Прочитанное назначение —
`c52517af`, coordinator task `2c91d1bf`, review `e784a9da`.
Исправления C01…03 committed/pushed в `212e37d4`; предшествующий metadata/native
checkpoint — `e2207dfc`. C04 committed `bfc84d5a`, Code summary — `6c94d37e`. Последующие проверки имеют собственные
source/helper/product pins.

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

- **C01:** source review без P1/P2 по сообщению root; 9/9 Native headless
  adapter checks прошли. Проверяется настоящее `DocumentSaveWindow`, публикация
  IDs до OK, delayed/failed history, дубли, порядок и отмена. Окно не показывалось.
  Chooser проверен на общей стадии принятия результата; GUI дочернего окна и
  фокус остаются отдельной проверкой. [Квитанция C01](../audits/agent-a-visual-parity-66-2026-10-25/r66-c01-person-publication-2026-10-28.json).
- **C02/C03:** source review прошёл; 8/8 общих controlled Core interaction tests
  завершились успешно. Это не две независимые восьмёрки и не проверка показанных
  меню страницы/миниатюр, rename-window/focus или ordinary entry. Точный test/Core
  pin и TRX приведены в текущей сводке.
- **C04:** исправленный candidate прошёл headless проверку точного helper и
  настоящего шаблона: empty 20, страницы 1/119/1000 — ширины 30/42/48, без
  horizontal scroll. Root Native build прошёл; фактический GUI-прогон идёт.
  Это ещё не physical 100/150/minimum/wide/Enter acceptance.

Root получил свежий фактический Search Empty при target-window 96 DPI:
client 560×446, 67 UIA nodes, activation OBSERVED. Затем сняты Search Filled,
Archive Filled, Disk Multiple и Email Empty при 96 DPI. Это диагностические
настоящие product views; paired visual acceptance им не присвоена. Raw Inspector
поле physical monitor DPI остаётся UNKNOWN и сохранено; сообщение root о
console 100% учитывается отдельно.

У Search Filled подтверждён конкретный дефект: legacy показывает чёрный префикс
«документ имеет код:» и синий код `[ 666001 ]`; WPF выводит всю descriptor/value
строку синим. Исправление source-backed formatter ещё требуется. Наличие снимка
Filled не означает принятия этого состояния.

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
